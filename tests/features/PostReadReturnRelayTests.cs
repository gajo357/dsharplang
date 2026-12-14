using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class PostReadReturnRelayTests
{
    private const string Module = """
        module Demo
        type Request { divisor: int
            readCleanup: int
            writeOpen: int
            writeCleanup: int
            expected: int
            reason: string }
        fn request(divisor: int, readCleanup: int, writeOpen: int, writeCleanup: int, expected: int, reason: string): Request {
            Request { divisor = divisor
                readCleanup = readCleanup
                writeOpen = writeOpen
                writeCleanup = writeCleanup
                expected = expected
                reason = reason }
        }
        fn reply(): Result<int, string> { Success(9) }
        fn isReadValue(result: Result<int, string>, expected: int): bool {
            match result {
                Success(value) => value == expected
                Error(_) => false
            }
        }
        fn isDeclined(result: Result<int, string>, expected: string): bool {
            match result {
                Success(_) => false
                Error(reason) => reason == expected
            }
        }
        fn identity(value: int): int { value }
        fn uncheckedReturn(reason: string): Result<int, string> { Error(reason) }
        async fn later(value: int): int { value }
        resource Reader(cleanup: int) {
            async read(divisor: int): int { 84 / await later(divisor) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Writer(value: int, cleanup: int) {
            async put(expected: int): Unit {
                let checked = 1 / await later(if value == expected { 1 } else { 0 })
                ()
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

    private const string Read = "let value = using reader = Reader(message.readCleanup) { await reader.read(message.divisor) }";
    private const string Write = "using writer = openWriter(value, message.writeOpen, message.writeCleanup) { await writer.put(message.expected) }";
    private const string Refuse = "return Error(message.reason)";
    private const string ReturnRead = "return Success(value)";
    private const string ThenReturn = "if value < 0 { " + Refuse + " } else { " + Write + " }";
    private const string ElseReturn = "if value >= 0 { " + Write + " } else { " + ReturnRead + " }";

    private static string Handler(string name, string selection, string read = Read, string relay = "await relay(2, message)") => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            {{read}}
            {{selection}}
            {{relay}}
        } }
        """;

    [Fact]
    public async Task ReleasedReadCanFinishHandleBeforeWriterAndOrdinaryRelay()
    {
        const string path = "post-read-return-relay.ds";
        var control = DSharpCompiler.Compile(Module +
            Handler("SkipControl", ThenReturn.Replace(Refuse, "()", StringComparison.Ordinal)), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0 && control.RequiresRuntime,
            $"Expected existing Unit skip: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(Module + Handler("ThenCaller", ThenReturn) +
            Handler("ElseCaller", ElseReturn), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected post-read return acceptance: {string.Join("; ", compiled.Diagnostics)}");
        var callers = new[] { "ThenCaller", "ElseCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        (string Source, string Code)[] rejected =
        [
            (Handler("Bad", ThenReturn.Replace("value < 0", "identity(value) < 0", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", ThenReturn.Replace("Error(message.reason)", "uncheckedReturn(message.reason)", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", ThenReturn.Replace(Write, "()", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", ThenReturn.Replace("value", "message.expected", StringComparison.Ordinal), read: ""), "DS2047"),
            (Handler("Bad", ThenReturn, read: "let value = message.expected"), "DS2047"),
            (Handler("Bad", ThenReturn.Replace("await writer.put(message.expected)",
                "let ignored = await Invoke<Worker>(message)\n await writer.put(message.expected)", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", ElseReturn, relay: "await relay(value, message)"), "DS2047"),
            (Handler("Bad", ThenReturn, relay: "await relay(2, message with { expected = value })"), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} for unchecked post-read return: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-post-read-return-relay-");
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
            Assert.Contains("Post-read return relay passed", output);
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
            throw new TimeoutException("Generated post-read return relay host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated post-read return relay host failed: {output}");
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
                int writeCleanup = 0, int expected = 42, string reason = "read declined") =>
                Call("request", divisor, readCleanup, writeOpen, writeCleanup, expected, reason);
            static Task Start(MethodInfo handle, object request, Dispatcher dispatcher) =>
                (Task)handle.Invoke(null, [dispatcher, request])!;
            static object Result(Task task) => task.GetType().GetProperty("Result")!.GetValue(task)!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                string[] names = [CALLER_METHODS];
                var refused = await Finish(Find(names[0]), Request(divisor: -2, writeOpen: 0, reason: "stored condition"));
                Require((bool)Call("isDeclined", refused, "stored condition"), "early return must preserve the typed refusal");
                var completed = await Finish(Find(names[1]), Request(divisor: -3, writeOpen: 0));
                Require((bool)Call("isReadValue", completed, -28), "early return must carry the actual read value");

                foreach (var name in names)
                {
                    var handle = Find(name);
                    await Accept(handle, Request());
                    await Accept(handle, Request(divisor: 3, expected: 28));

                    await Reject<DivideByZeroException>(handle, Request(divisor: 0));
                    await Reject<OverflowException>(handle, Request(divisor: -2, readCleanup: 1, writeOpen: 0));
                    await Reject<OverflowException>(handle, Request(readCleanup: 1, writeOpen: 0));
                    await Reject<DivideByZeroException>(handle, Request(writeOpen: 0, writeCleanup: 1));
                    await Reject<OverflowException>(handle, Request(writeCleanup: 1, expected: 40));
                }
                Console.WriteLine("Post-read return relay passed");
            }

            static async Task<object> Finish(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0, "early return must skip Invoke");
                return Result(pending);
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
