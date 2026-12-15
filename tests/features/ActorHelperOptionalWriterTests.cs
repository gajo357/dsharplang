using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorHelperOptionalWriterTests
{
    private const string Module = """
        module Demo
        type Request { readOpen: int
            readDivisor: int
            readCleanup: int
            writeOpen: int
            writeCleanup: int
            expected: int
            readerDeclines: bool
            writerDeclines: bool }
        fn request(readOpen: int, readDivisor: int, readCleanup: int, writeOpen: int, writeCleanup: int,
            expected: int, readerDeclines: bool, writerDeclines: bool): Request {
            Request { readOpen = readOpen
                readDivisor = readDivisor
                readCleanup = readCleanup
                writeOpen = writeOpen
                writeCleanup = writeCleanup
                expected = expected
                readerDeclines = readerDeclines
                writerDeclines = writerDeclines }
        }
        fn reply(): Result<int, string> { Success(9) }
        fn isRefusal(result: Result<int, string>, expected: string): bool {
            match result {
                Success(_) => false
                Error(reason) => reason == expected
            }
        }
        fn isZero(result: Result<int, string>): bool {
            match result {
                Success(value) => value == 0
                Error(_) => false
            }
        }
        fn identity(value: int): int { value }
        fn ignoredWork(): Unit { () }
        async fn later(value: int): int { value }
        resource Reader(seed: int, cleanup: int) {
            async read(divisor: int, decline: bool): Result<int, string> {
                let value = seed / await later(divisor)
                if decline { Error("reader declined") } else { Success(value) }
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Writer(seed: int, cleanup: int) {
            async put(value: int, expected: int, decline: bool): Result<Unit, string> {
                let valid = if seed == expected { if value == expected { 1 } else { 0 } } else { 0 }
                let checked = 1 / await later(valid)
                if decline { Error("writer declined") } else { Success() }
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openReader(divisor: int, marker: int, cleanup: int): Reader { Reader(84 / divisor / marker, cleanup) }
        fn openWriter(value: int, divisor: int, cleanup: int): Writer { Writer(value / divisor, cleanup) }
        actor Worker { Handle(message: Request): Result<int, string> { Success(message.expected) } }
        """;

    private const string Read = "let value = (using reader = openReader(message.readOpen, marker, message.readCleanup) { " +
        "await reader.read(message.readDivisor, message.readerDeclines) })?";
    private const string Operation = "(await writer.put(value, message.expected, message.writerDeclines))?";
    private const string Write = "using writer = openWriter(value, message.writeOpen, message.writeCleanup) { " + Operation + " }";
    private const string Guard = "if value == 0 { return Success(value) } else { () }";
    private const string Invoke = "await Invoke<Worker>(message)";

    private const string Conditional = "if value > 0 { " + Write + " } else { () }";
    private static readonly string Matched = """
        match value {
            selected when selected > 0 => WRITE
            _ => ()
        }
        """.Replace("WRITE", Write.Replace("value", "selected", StringComparison.Ordinal), StringComparison.Ordinal);

    private static string Helper(string name, string selection, string guard = "",
        string invoke = Invoke, string entry = "await finish(2, message)") => $$"""

        actor {{name}} {
            async finish(marker: int, message: Request): Result<int, string> {
                {{Read}}
                {{guard}}
                {{selection}}
                {{invoke}}
            }
            Handle(message: Request): Result<int, string> { {{entry}} }
        }
        """;

    private static string Direct(string name, string selection) => $$"""

        actor {{name}} {
            Handle(message: Request): Result<int, string> {
                {{Read.Replace(", marker,", ", 2,", StringComparison.Ordinal)}}
                {{selection}}
                {{Invoke}}
            }
        }
        """;

    [Fact]
    public async Task AwaitedHelperSelectsOnlyTheNeededWriterBeforeInvoke()
    {
        const string path = "actor-helper-optional-writer.ds";
        var controls = Module + Direct("DirectConditional", Conditional) + Direct("DirectMatched", Matched) +
            Helper("Fixed", Write);
        var control = DSharpCompiler.Compile(controls, path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0 && control.RequiresRuntime,
            $"Expected direct optional writer and fixed helper writer controls: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(Module + Helper("ConditionalCaller", Conditional) +
            Helper("MatchedCaller", Matched, guard: Guard), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked helper writer selection: {string.Join("; ", compiled.Diagnostics)}");
        var callers = new[] { "ConditionalCaller", "MatchedCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        (string Source, string Code)[] rejected =
        [
            (Helper("Bad", Conditional.Replace("value > 0", "identity(value) > 0", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", Matched.Replace("selected > 0", "identity(selected) > 0", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", Matched.Replace("_ => ()", "", StringComparison.Ordinal)), "DS2020"),
            (Helper("Bad", Conditional.Replace(Write, "()", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", Conditional.Replace("else { () }", "else { ignoredWork() }", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", Conditional.Replace("await writer.put", "writer.put", StringComparison.Ordinal)), "DS2041"),
            (Helper("Bad", Conditional.Replace(Operation, "let ignored = " + Invoke + "\n ()", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", Matched, invoke: "await Invoke<Worker>(message with { expected = selected })"), "DS2007"),
            (Helper("Bad", Conditional + "\n" + Write), "DS2047"),
            (Helper("Bad", Conditional, invoke: "await Invoke<Worker>(message with { expected = value })"), "DS2047"),
            (Helper("Bad", Conditional, entry: "await finish(identity(2), message)"), "DS2047"),
            (Helper("Bad", Conditional, entry: "await finish(2, message with { expected = 21 })"), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code}: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime ABI missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-helper-optional-writer-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            var names = string.Join(", ", callers.Select(actor => $"\"{actor.ImplementationName}\""));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHODS", names, StringComparison.Ordinal));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.csproj"), $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <TargetFramework>net11.0</TargetFramework>
                    <ImplicitUsings>enable</ImplicitUsings>
                    <Nullable>enable</Nullable>
                    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                  </PropertyGroup>
                  <ItemGroup><Reference Include="DSharp.Runtime"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup>
                </Project>
                """);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "global.json"),
                """{"sdk":{"version":"11.0.100","rollForward":"disable"}}""");
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "NuGet.Config"),
                "<configuration><packageSources><clear/></packageSources></configuration>");
            await Run(directory.FullName, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            var output = await Run(directory.FullName, Path.Combine(directory.FullName, "bin/Release/net11.0/Generated.dll"));
            Assert.Contains("Actor helper optional writer passed", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    private static async Task<string> Run(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException("Generated actor helper optional writer host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated actor helper optional writer host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
            static readonly MethodInfo[] Methods = typeof(Program).Assembly.GetTypes()
                .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.Public |
                    BindingFlags.NonPublic | BindingFlags.DeclaredOnly)).ToArray();
            static MethodInfo Find(string name) => Methods.Single(method => method.Name == name);
            static object Call(string method, params object[] values) => Find(method).Invoke(null, values)!;
            static object Request(int readOpen = 1, int readDivisor = 2, int readCleanup = 0, int writeOpen = 1,
                int writeCleanup = 0, int expected = 21, bool readerDeclines = false, bool writerDeclines = false) =>
                Call("request", readOpen, readDivisor, readCleanup, writeOpen, writeCleanup, expected, readerDeclines, writerDeclines);
            static Task Start(MethodInfo handle, object request, Dispatcher dispatcher) =>
                (Task)handle.Invoke(null, [dispatcher, request])!;
            static object Result(Task task) => task.GetType().GetProperty("Result")!.GetValue(task)!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                string[] names = [CALLER_METHODS];
                foreach (var name in names)
                {
                    var handle = Find(name);
                    await Accept(handle, Request());
                    await Accept(handle, Request(readDivisor: 3, expected: 14));
                    await Accept(handle, Request(readDivisor: -2, writeOpen: 0, writeCleanup: 1, writerDeclines: true));
                    var readerRefusal = await FinishWithoutInvoke(handle, Request(readerDeclines: true, writeOpen: 0));
                    Require((bool)Call("isRefusal", readerRefusal, "reader declined"), "reader refusal must skip the writer");
                    var writerRefusal = await FinishWithoutInvoke(handle, Request(writerDeclines: true));
                    Require((bool)Call("isRefusal", writerRefusal, "writer declined"), "writer refusal must survive release");
                    await Reject<DivideByZeroException>(handle, Request(readOpen: 0, readCleanup: 1, writeCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(readDivisor: 0));
                    await Reject<OverflowException>(handle, Request(readDivisor: 0, readCleanup: 1));
                    await Reject<OverflowException>(handle, Request(readerDeclines: true, readCleanup: 1, writeOpen: 0));
                    await Reject<OverflowException>(handle, Request(readCleanup: 1, writeOpen: 0));
                    await Reject<DivideByZeroException>(handle, Request(writeOpen: 0, writeCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(expected: 22));
                    await Reject<OverflowException>(handle, Request(expected: 22, writeCleanup: 1));
                    await Reject<OverflowException>(handle, Request(writerDeclines: true, writeCleanup: 1));
                    await Reject<OverflowException>(handle, Request(writeCleanup: 1));
                }
                var guarded = await FinishWithoutInvoke(Find(names[1]), Request(readDivisor: 85, writeOpen: 0));
                Require((bool)Call("isZero", guarded), "the early guard must run before opening the writer");
                Console.WriteLine("Actor helper optional writer passed");
            }

            static async Task Accept(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && !pending.IsCompleted, "helper must await one Invoke after the selected owned work");
                var reply = Call("reply");
                dispatcher.Reply.SetResult(reply);
                await pending.WaitAsync(Timeout);
                Require(ReferenceEquals(Result(pending), reply), "helper must forward the exact reply");
            }

            static async Task<object> FinishWithoutInvoke(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0, "early outcome must skip Invoke");
                return Result(pending);
            }

            static async Task Reject<T>(MethodInfo handle, object request) where T : Exception
            {
                var dispatcher = new Dispatcher(request);
                try { await Start(handle, request, dispatcher).WaitAsync(Timeout); throw new Exception("expected a resource fault"); }
                catch (T) { }
                Require(dispatcher.Calls == 0, "resource failure must prevent Invoke");
            }
        }

        sealed class Dispatcher(object request) : IActorDispatcher
        {
            public int Calls;
            public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<object> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public async Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if (route.Key != "Demo.Worker" || !ReferenceEquals(request, message))
                    throw new Exception("the helper must send the unchanged original request");
                Entered.SetResult();
                return (TResult)await Reply.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
