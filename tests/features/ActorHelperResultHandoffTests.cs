using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorHelperResultHandoffTests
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
        type Recorded { amount: int }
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
        fn unchecked(value: int): Result<int, string> { Success(value) }
        resource Writer(seed: int, cleanup: int) {
            async put(value: int, expected: int, decline: bool): Result<int, string> {
                let valid = if seed == expected { if value == expected { 1 } else { 0 } } else { 0 }
                let checked = 1 / await later(valid)
                if decline { Error("writer declined") } else { Success(seed + value) }
            }
            async incompatible(): Result<int, bool> { Error(false) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openReader(divisor: int, marker: int, cleanup: int): Reader { Reader(84 / divisor / marker, cleanup) }
        fn openWriter(value: int, divisor: int, cleanup: int): Writer { Writer(value / divisor, cleanup) }
        actor RecordedWorker { Handle(message: Recorded): Result<int, string> { Success(message.amount) } }
        actor Worker { Handle(message: Request): Result<int, string> { Success(message.expected) } }
        """;

    private const string Read = "let value = (using reader = openReader(message.readOpen, marker, message.readCleanup) { " +
        "await reader.read(message.readDivisor, message.readerDeclines) })?";
    private const string Operation = "await writer.put(value, message.expected, message.writerDeclines)";
    private const string WriterScope = "using writer = openWriter(value, message.writeOpen, message.writeCleanup)";
    private const string AfterWrite = "let receipt = (" + WriterScope + " { " + Operation + " })?";
    private const string InsideWrite = "let receipt = " + WriterScope + " { (" + Operation + ")? }";
    private const string UnitWrite = WriterScope + " { let ignored = (" + Operation + ")?\n () }";
    private const string Guard = "if value == 0 { return Success(value) } else { () }";
    private const string Invoke = "await Invoke<RecordedWorker>(Recorded { amount = receipt })";
    private const string OriginalInvoke = "await Invoke<Worker>(message)";

    private static string Helper(string name, string read = Read, string guard = "", string write = AfterWrite,
        string invoke = Invoke, string entry = "await finish(2, message)") => $$"""

        actor {{name}} {
            async finish(marker: int, message: Request): Result<int, string> {
                {{read}}
                {{guard}}
                {{write}}
                {{invoke}}
            }
            Handle(message: Request): Result<int, string> { {{entry}} }
        }
        """;

    [Fact]
    public async Task AwaitedHelperPassesReleasedWriterReceiptToDistinctInvoke()
    {
        const string path = "actor-helper-result-handoff.ds";
        var direct = $$"""

            actor Direct {
                Handle(message: Request): Result<int, string> {
                    {{Read.Replace(", marker,", ", 2,", StringComparison.Ordinal)}}
                    {{AfterWrite}}
                    {{Invoke}}
                }
            }
            """;
        var control = DSharpCompiler.Compile(Module + direct + Helper("UnitControl", write: UnitWrite, invoke: OriginalInvoke), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0 && control.RequiresRuntime,
            $"Expected the direct receipt and Unit helper controls: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(Module + Helper("After") + Helper("InsideGuarded", guard: Guard, write: InsideWrite), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected a checked immutable writer receipt: {string.Join("; ", compiled.Diagnostics)}");
        var callers = new[] { "After", "InsideGuarded" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        (string Source, string Code)[] rejected =
        [
            (Helper("Bad", write: AfterWrite.Replace("await writer.put", "writer.put", StringComparison.Ordinal)), "DS2041"),
            (Helper("Bad", write: AfterWrite.Replace(Operation, "await writer.incompatible()", StringComparison.Ordinal)), "DS2025"),
            (Helper("Bad", write: AfterWrite.Replace(Operation, "let blocked = " + OriginalInvoke + "\n " + Operation, StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", write: "let receipt = unchecked(value)?"), "DS2047"),
            (Helper("Bad", write: AfterWrite.Replace("openWriter(value,", "openWriter(identity(value),", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", write: AfterWrite + "\n let alias = receipt",
                invoke: Invoke.Replace("= receipt", "= alias", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", write: AfterWrite + "\n " + AfterWrite.Replace("let receipt", "let extra", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", invoke: "await Invoke<Worker>(message with { expected = receipt })"), "DS2047"),
            (Helper("Bad", entry: "await finish(identity(2), message)"), "DS2047")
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

        var directory = Directory.CreateTempSubdirectory("dsharp-helper-result-handoff-");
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
            Assert.Contains("Actor helper result handoff passed", output);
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
            throw new TimeoutException("Generated actor helper handoff host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated actor helper handoff host failed: {output}");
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
                    await Accept(handle, Request(), expectedReceipt: 42);
                    await Accept(handle, Request(readDivisor: 3, expected: 14), expectedReceipt: 28);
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
                Console.WriteLine("Actor helper result handoff passed");
            }

            static async Task Accept(MethodInfo handle, object request, int expectedReceipt)
            {
                var dispatcher = new Dispatcher(expectedReceipt);
                var pending = Start(handle, request, dispatcher);
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && !pending.IsCompleted, "helper must await one Invoke after both scopes");
                var reply = Call("reply");
                dispatcher.Reply.SetResult(reply);
                await pending.WaitAsync(Timeout);
                Require(ReferenceEquals(Result(pending), reply), "helper must forward the exact reply");
            }

            static async Task<object> FinishWithoutInvoke(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher();
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0, "early outcome must skip Invoke");
                return Result(pending);
            }

            static async Task Reject<T>(MethodInfo handle, object request) where T : Exception
            {
                var dispatcher = new Dispatcher();
                try { await Start(handle, request, dispatcher).WaitAsync(Timeout); throw new Exception("expected a resource fault"); }
                catch (T) { }
                Require(dispatcher.Calls == 0, "resource failure must prevent Invoke");
            }
        }

        sealed class Dispatcher(int? expectedReceipt = null) : IActorDispatcher
        {
            public int Calls;
            public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<object> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public async Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if (route.Key != "Demo.RecordedWorker" || expectedReceipt is not int receipt ||
                    !Equals(message?.GetType().GetProperty("amount")?.GetValue(message), receipt))
                    throw new Exception("Invoke must receive the completed writer receipt on the distinct contract");
                Entered.SetResult();
                return (TResult)await Reply.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
