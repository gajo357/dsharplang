using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class DerivedReadRelayTests
{
    private const string Module = """
        module Demo
        type Request { divisor: int
            readCleanup: int
            writeOpen: int
            writeCleanup: int
            fallback: int
            expected: int
            tag: string }
        fn request(divisor: int, readCleanup: int, writeOpen: int, writeCleanup: int,
            fallback: int, expected: int, tag: string): Request {
            Request { divisor = divisor
                readCleanup = readCleanup
                writeOpen = writeOpen
                writeCleanup = writeCleanup
                fallback = fallback
                expected = expected
                tag = tag }
        }
        fn reply(): Result<int, string> { Success(4) }
        fn identity(value: int): int { value }
        type Reading { amount: int
            key: string }
        async fn later(value: int): int { value }
        resource Reader(cleanup: int) {
            async read(divisor: int): int { 84 / await later(divisor) }
            async readList(divisor: int): List<int> { [84 / await later(divisor)] }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Writer(initial: Reading, cleanup: int) {
            async put(expected: int, tag: string): Unit {
                let valid = if initial.amount == expected && initial.key == tag { 1 } else { 0 }
                let checked = 1 / await later(valid)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openWriter(input: Reading, divisor: int, cleanup: int): Writer {
            let check = 1 / divisor
            Writer(input, cleanup)
        }
        actor Worker { Handle(message: Request): Result<int, string> { Success(message.expected) } }
        async fn relay(marker: int, message: Request): Result<int, string> { await Invoke<Worker>(message) }
        """;

    private const string Read = "let value = using reader = Reader(message.readCleanup) { await reader.read(message.divisor) }";
    private const string Conditional = "if value < 0 { message.fallback } else { value }";
    private const string Matched = """
        match value {
            negative when negative < 0 => message.fallback
            _ => value
        }
        """;
    private const string Operation = "await writer.put(message.expected, message.tag)";
    private const string Write = "using writer = openWriter(input, message.writeOpen, message.writeCleanup) { " + Operation + " }";
    private const string Input = """
        let input = Reading { amount = amount
            key = message.tag }
        """;

    private static string Actor(string name, string preparation, string work, string result = "await relay(2, message)") => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            {{preparation}}
            {{work}}
            {{result}}
        } }
        """;

    private static string Handler(string name, string selector, string read = Read,
        string write = Write, string result = "await relay(2, message)") =>
        Actor(name, read + "\nlet amount = " + selector + "\n" + Input, write, result);

    [Fact]
    public async Task ReleasedReadCanBeTransformedBeforeWriterAndOrdinaryRelay()
    {
        const string path = "derived-read-relay.ds";
        const string direct = "await Invoke<Worker>(message)";
        var controls = DSharpCompiler.Compile(Module +
            Handler("DirectConditional", Conditional, result: direct) +
            Handler("DirectMatched", Matched, result: direct), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0 && controls.RequiresRuntime,
            $"Expected direct control acceptance: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(Module + Handler("ConditionalCaller", Conditional) +
            Handler("MatchedCaller", Matched), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected derived reader relay acceptance: {string.Join("; ", compiled.Diagnostics)}");
        var callers = new[] { "ConditionalCaller", "MatchedCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        const string list = "let values = using reader = Reader(message.readCleanup) { await reader.readList(message.divisor) }";
        const string loop = """
            for item in values {
                using writer = openWriter(Reading { amount = item
                    key = message.tag }, message.writeOpen, message.writeCleanup) {
                    await writer.put(message.expected, message.tag)
                }
            }
            """;
        var loopControl = DSharpCompiler.Compile(Module + Actor("LoopControl", list, loop), path);
        Assert.True(loopControl.CSharp is not null && loopControl.Diagnostics.Count == 0,
            $"Expected exact materialized-list control: {string.Join("; ", loopControl.Diagnostics)}");

        (string Source, string Code)[] rejected =
        [
            (Handler("Bad", "identity(value)"), "DS2047"),
            (Handler("Bad", Conditional, read: "let marker = message.expected\n" + Read), "DS2047"),
            (Handler("Bad", Matched.Replace("negative < 0", "identity(negative) < 0", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", Conditional, write: Write.Replace("input,", "Reading { amount = identity(amount)\n key = message.tag },", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", Conditional, write: Write.Replace(Operation,
                "let ignored = await Invoke<Worker>(message)\n " + Operation, StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", Conditional, result: "await relay(2, message with { expected = amount })"), "DS2047"),
            (Handler("Bad", Matched, result: "await relay(amount, message)"), "DS2047"),
            (Actor("Bad", list + "\nlet alias = values", loop.Replace("in values", "in alias", StringComparison.Ordinal)), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} for unchecked derived data: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-derived-read-relay-");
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
            Assert.Contains("Derived read relay passed", output);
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
            throw new TimeoutException("Generated derived read relay host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated derived read relay host failed: {output}");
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
            static object Request(int divisor = 2, int readCleanup = 0, int writeOpen = 1,
                int writeCleanup = 0, int fallback = 17, int expected = 42, string tag = "first") =>
                Call("request", divisor, readCleanup, writeOpen, writeCleanup, fallback, expected, tag);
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
                    await Accept(handle, Request(divisor: -3, fallback: 25, expected: 25, tag: "second"));

                    await Reject<DivideByZeroException>(handle, Request(divisor: 0));
                    await Reject<OverflowException>(handle, Request(divisor: 0, readCleanup: 1));
                    await Reject<OverflowException>(handle, Request(readCleanup: 1, writeOpen: 0));
                    await Reject<DivideByZeroException>(handle, Request(writeOpen: 0, writeCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(divisor: -3));
                    await Reject<OverflowException>(handle, Request(divisor: -3, writeCleanup: 1));
                }
                Console.WriteLine("Derived read relay passed");
            }

            static async Task Accept(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && !pending.IsCompleted, "the Handle must await one Invoke");
                var reply = Call("reply");
                dispatcher.Reply.SetResult(reply);
                await pending.WaitAsync(Timeout);
                Require(ReferenceEquals(Result(pending), reply), "Invoke must forward the exact result");
            }

            static async Task Reject<T>(MethodInfo handle, object request) where T : Exception
            {
                var dispatcher = new Dispatcher(request);
                try { await Start(handle, request, dispatcher).WaitAsync(Timeout); throw new Exception("expected a resource fault"); }
                catch (T) { }
                Require(dispatcher.Calls == 0, "a resource fault must prevent Invoke");
            }
        }

        sealed class Dispatcher(object expected) : IActorDispatcher
        {
            public int Calls;
            public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<object> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public async Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if (route.Key != "Demo.Worker" || !ReferenceEquals(expected, message))
                    throw new Exception("Invoke must retain the original request and target");
                Entered.SetResult();
                return (TResult)await Reply.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
