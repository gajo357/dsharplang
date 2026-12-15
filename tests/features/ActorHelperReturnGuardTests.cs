using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorHelperReturnGuardTests
{
    private const string Module = """
        module Demo
        type Request { divisor: int
            readOpen: int
            readCleanup: int
            reason: string }
        fn request(divisor: int, readOpen: int, readCleanup: int, reason: string): Request {
            Request { divisor = divisor
                readOpen = readOpen
                readCleanup = readCleanup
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
        resource Reader(seed: int, cleanup: int) {
            async read(divisor: int): int { seed / await later(divisor) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openReader(divisor: int, factor: int, cleanup: int): Reader { Reader(84 / divisor / factor, cleanup) }
        actor Worker { Handle(message: Request): Result<int, string> { Success(message.divisor) } }
        actor OtherWorker { Handle(message: Request): int { message.divisor } }
        """;

    private const string Read = "let value = using reader = openReader(message.readOpen, marker, message.readCleanup) { await reader.read(message.divisor) }";
    private const string Refuse = "if value < 0 { return Error(message.reason) } else { () }";
    private const string Zero = "if value != 0 { () } else { return Success(value) }";

    private static string Handler(string name, string guard = Refuse, string read = Read,
        string invoke = "await Invoke<Worker>(message)", string handle = "await finish(2, message)") => $$"""

        actor {{name}} {
            async finish(marker: int, message: Request): Result<int, string> {
                {{read}}
                {{guard}}
                {{invoke}}
            }
            Handle(message: Request): Result<int, string> { {{handle}} }
        }
        """;

    [Fact]
    public async Task AwaitedActorHelperReturnsCheckedOutcomeAfterReaderRelease()
    {
        const string path = "actor-helper-return-guard.ds";
        var compiled = DSharpCompiler.Compile(Module + Handler("RefuseCaller") + Handler("ZeroCaller", Zero), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked actor helper return guards: {string.Join("; ", compiled.Diagnostics)}");
        var callers = new[] { "RefuseCaller", "ZeroCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        string[] rejected =
        [
            Handler("Bad", guard: "", read: Refuse.Replace("value <", "message.divisor <", StringComparison.Ordinal) + "\n" + Read),
            Handler("Bad", read: "let value = message.divisor"),
            Handler("Bad", Refuse.Replace("value < 0", "identity(value) < 0", StringComparison.Ordinal)),
            Handler("Bad", Refuse.Replace("Error(message.reason)", "uncheckedReturn(message.reason)", StringComparison.Ordinal)),
            Handler("Bad", Refuse.Replace("else { () }", "else { let extra = value\n () }", StringComparison.Ordinal)),
            Handler("Bad", guard: "let extra = value"),
            Handler("Bad", read: Read.Replace("await reader.read(message.divisor)",
                "await Invoke<OtherWorker>(message)", StringComparison.Ordinal)),
            Handler("Bad", invoke: "await Invoke<Worker>(message with { divisor = value })"),
            Handler("Bad", handle: "await finish(2, message with { divisor = 2 })"),
            Handler("Bad", handle: "await finish(identity(2), message)")
        ];
        foreach (var code in rejected)
        {
            var result = DSharpCompiler.Compile(Module + code, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected located DS2047 for unchecked actor helper return: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-helper-return-guard-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            var methodNames = string.Join(", ", callers.Select(actor => $"\"{actor.ImplementationName}\""));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHODS", methodNames, StringComparison.Ordinal));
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
            Assert.Contains("Actor helper return guards passed", output);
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
            throw new TimeoutException("Generated actor helper return guard host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated actor helper return guard host failed: {output}");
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
            static object Request(int divisor = 2, int readOpen = 1, int readCleanup = 0, string reason = "read declined") =>
                Call("request", divisor, readOpen, readCleanup, reason);
            static Task Start(MethodInfo handle, object request, Dispatcher dispatcher) =>
                (Task)handle.Invoke(null, [dispatcher, request])!;
            static object Result(Task task) => task.GetType().GetProperty("Result")!.GetValue(task)!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                string[] names = [CALLER_METHODS];
                var refusal = Find(names[0]);
                var zero = Find(names[1]);
                var refused = await Finish(refusal, Request(divisor: -2, reason: "helper declined"));
                Require((bool)Call("isDeclined", refused, "helper declined"), "the helper must preserve the typed refusal");
                var zeroResult = await Finish(zero, Request(divisor: 85));
                Require((bool)Call("isReadValue", zeroResult, 0), "the helper must preserve its zero result");

                foreach (var (name, stoppingDivisor) in new[] { (names[0], -2), (names[1], 85) })
                {
                    var handle = Find(name);
                    await Accept(handle, Request());
                    await Accept(handle, Request(divisor: 3));

                    await Reject<DivideByZeroException>(handle, Request(readOpen: 0, readCleanup: 1, divisor: stoppingDivisor));
                    await Reject<DivideByZeroException>(handle, Request(divisor: 0));
                    await Reject<OverflowException>(handle, Request(divisor: 0, readCleanup: 1));
                    await Reject<OverflowException>(handle, Request(divisor: stoppingDivisor, readCleanup: 1));
                    await Reject<OverflowException>(handle, Request(readCleanup: 1));
                }
                Console.WriteLine("Actor helper return guards passed");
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
