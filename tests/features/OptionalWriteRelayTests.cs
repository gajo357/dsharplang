using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class OptionalWriteRelayTests
{
    private const string Module = """
        module Demo
        type Request { readDivisor: int
            readCleanup: int
            writeDivisor: int
            writeCleanup: int
            expected: int
            decline: bool }
        fn request(readDivisor: int, readCleanup: int, writeDivisor: int, writeCleanup: int,
            expected: int, decline: bool): Request {
            Request { readDivisor = readDivisor
                readCleanup = readCleanup
                writeDivisor = writeDivisor
                writeCleanup = writeCleanup
                expected = expected
                decline = decline }
        }
        fn identity(value: int): int { value }
        fn ignoredWork(): Unit { () }
        fn reply(): Result<int, string> { Success(42) }
        fn isDeclined(result: Result<int, string>): bool {
            match result {
                Success(_) => false
                Error(reason) => reason == "writer declined"
            }
        }
        async fn later(value: int): int { value }
        resource Reader(cleanup: int) {
            async read(divisor: int): int { 84 / await later(divisor) }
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
        fn openWriter(value: int, divisor: int, cleanup: int): Writer { Writer(value / divisor, cleanup) }
        actor Worker { Handle(message: Request): Result<int, string> { Success(message.expected) } }
        async fn relay(marker: int, message: Request): Result<int, string> { await Invoke<Worker>(message) }
        """;

    private const string Read = "let value = using reader = Reader(message.readCleanup) { await reader.read(message.readDivisor) }";
    private const string Operation = "(await writer.put(value, message.expected, message.decline))?";
    private const string Write = "using writer = openWriter(value, message.writeDivisor, message.writeCleanup) { " + Operation + " }";

    private const string Conditional = "if value > 0 { " + Write + " } else { () }";

    private static readonly string Matched = """
        match value {
            selected when selected > 0 => WRITE
            _ => ()
        }
        """.Replace("WRITE", Write.Replace("value", "selected", StringComparison.Ordinal), StringComparison.Ordinal);

    private static string Handler(string name, string selection, string read = Read,
        string result = "await relay(2, message)") => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            {{read}}
            {{selection}}
            {{result}}
        } }
        """;

    [Fact]
    public async Task ReleasedReadSelectsOnlyTheNeededWriterBeforeOrdinaryRelay()
    {
        const string path = "optional-write-relay.ds";
        var direct = Handler("DirectConditional", Conditional, result: "await Invoke<Worker>(message)") +
            Handler("DirectMatched", Matched, result: "await Invoke<Worker>(message)");
        var control = DSharpCompiler.Compile(Module + direct, path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0 && control.RequiresRuntime,
            $"Expected direct control acceptance: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(Module + Handler("ConditionalCaller", Conditional) +
            Handler("MatchedCaller", Matched), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected optional write acceptance: {string.Join("; ", compiled.Diagnostics)}");
        var callers = new[] { "ConditionalCaller", "MatchedCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        (string Handler, string Code)[] rejectedSources =
        [
            (Handler("Bad", Conditional.Replace("value > 0", "identity(value) > 0", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", Matched.Replace("selected > 0", "identity(selected) > 0", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", Matched.Replace("_ => ()", "", StringComparison.Ordinal)), "DS2020"),
            (Handler("Bad", Conditional.Replace(Write, "()", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", Conditional.Replace("else { () }", "else { ignoredWork() }", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", Conditional.Replace(Operation, "let ignored = await Invoke<Worker>(message)\n ()", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", Matched, result: "await relay(selected, message)"), "DS2007"),
            (Handler("Bad", Conditional, read: "let value = identity(message.readDivisor)"), "DS2047")
        ];
        foreach (var (handler, code) in rejectedSources)
        {
            var rejected = DSharpCompiler.Compile(Module + handler, path);
            Assert.Null(rejected.CSharp);
            Assert.True(rejected.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} in optional write relay: {string.Join("; ", rejected.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-optional-write-relay-");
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
            Assert.Contains("optional write relay passed", output);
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
            throw new TimeoutException("Generated optional write relay host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated optional write relay host failed: {output}");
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
            static object Request(int readDivisor = 2, int readCleanup = 0, int writeDivisor = 1,
                int writeCleanup = 0, int expected = 42, bool decline = false) =>
                Call("request", readDivisor, readCleanup, writeDivisor, writeCleanup, expected, decline);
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
                    await Accept(handle, Request(readDivisor: 3, expected: 28));
                    await Accept(handle, Request(readDivisor: -2, writeDivisor: 0, writeCleanup: 1, decline: true));
                    var businessRequest = Request(decline: true);
                    var declined = new Dispatcher(businessRequest);
                    var business = Start(handle, businessRequest, declined);
                    await business.WaitAsync(Timeout);
                    Require(declined.Calls == 0 && (bool)Call("isDeclined", Result(business)),
                        "the typed writer error must propagate after release and before Invoke");

                    await Reject<DivideByZeroException>(handle, Request(readDivisor: 0));
                    await Reject<OverflowException>(handle, Request(readCleanup: 1, writeDivisor: 0));
                    await Reject<OverflowException>(handle, Request(readDivisor: -2, readCleanup: 1, writeDivisor: 0));
                    await Reject<DivideByZeroException>(handle, Request(writeDivisor: 0, writeCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(expected: 9));
                    await Reject<OverflowException>(handle, Request(expected: 9, writeCleanup: 1));
                    await Reject<OverflowException>(handle, Request(writeCleanup: 1, decline: true));
                }
                Console.WriteLine("optional write relay passed");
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
