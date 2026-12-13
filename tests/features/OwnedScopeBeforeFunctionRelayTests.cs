using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class OwnedScopeBeforeFunctionRelayTests
{
    private const string Prefix = """
        if message.prepare {
            using prep = Prep(message.prepCleanup) { await prep.check(message.prepInput) }
        } else { () }
        """;

    private static SourceFile[] Sources(string prefix = Prefix, string relay = "await Routing.route(2, message)") =>
    [
        new("contracts.ds", """
            module Contracts
            type Request { prepare: bool
                prepInput: int
                prepCleanup: int
                relayOpen: int
                relayInput: int
                relayCleanup: int }
            """),
        new("targets.ds", """
            module Targets
            import Contracts
            actor Worker { Handle(message: Request): int { message.relayInput } }
            """),
        new("dispatching.ds", """
            module Dispatching
            import Contracts
            import Targets
            async fn later(value: int): int { value }
            resource Session(seed: int, cleanup: int) {
                async check(input: int): Unit {
                    let required = if seed == 42 { input } else { 0 }
                    let checked = 1 / await later(required)
                    ()
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            async fn send(factor: int, message: Request): int {
                using session = Session(84 / message.relayOpen / factor, message.relayCleanup) {
                    await session.check(message.relayInput)
                }
                await Invoke<Targets.Worker>(message)
            }
            """),
        new("routing.ds", """
            module Routing
            import Contracts
            import Dispatching
            async fn route(factor: int, message: Request): int { await Dispatching.send(factor, message) }
            """),
        new("actors.ds", $$"""
            module Actors
            import Contracts
            import Routing
            async fn later(value: int): int { value }
            fn flag(value: bool): bool { value }
            fn identity(value: int): int { value }
            resource Prep(cleanup: int) {
                async check(input: int): Unit {
                    let checked = 84 / await later(input)
                    ()
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            actor Caller { Handle(message: Request): int {
                {{prefix}}
                {{relay}}
            } }
            """)
    ];

    [Fact]
    public async Task HandleFinishesOrSkipsItsScopeBeforeAwaitingAQualifiedFunctionRelay()
    {
        var control = DSharpCompiler.Compile(Sources(prefix: ""));
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0 && control.RequiresRuntime,
            string.Join("; ", control.Diagnostics));
        var compiled = DSharpCompiler.Compile(Sources());
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Actors.Caller");
        Assert.Empty(caller.Dependencies);
        Assert.True(caller.RequiresDispatcher);

        const string copied = "Request { prepare = message.prepare\n prepInput = message.prepInput\n prepCleanup = message.prepCleanup\n relayOpen = message.relayOpen\n relayInput = message.relayInput\n relayCleanup = message.relayCleanup }";
        (string Prefix, string Relay, string Code)[] invalid =
        [
            (Prefix.Replace("message.prepare", "flag(message.prepare)", StringComparison.Ordinal), "await Routing.route(2, message)", "DS2047"),
            (Prefix.Replace("Prep(message.prepCleanup)", "Prep(identity(message.prepCleanup))", StringComparison.Ordinal), "await Routing.route(2, message)", "DS2047"),
            ("if message.prepare { () } else { () }", "await Routing.route(2, message)", "DS2047"),
            (Prefix.Replace("await prep.check", "prep.check", StringComparison.Ordinal), "await Routing.route(2, message)", "DS2041"),
            (Prefix, "await Routing.route(identity(2), message)", "DS2047"),
            (Prefix, "await Routing.route(2, " + copied + ")", "DS2047"),
            ("", "using prep = Prep(0) { await Routing.route(2, message) }", "DS2041"),
            (Prefix + "\nlet forwarded = async () => { await Routing.route(2, message) }", "await forwarded()", "DS2047"),
            (Prefix + "\nusing extra = Prep(0) { await extra.check(message.prepInput) }", "await Routing.route(2, message)", "DS2047")
        ];
        foreach (var (prefix, relay, code) in invalid)
        {
            var rejected = DSharpCompiler.Compile(Sources(prefix, relay));
            Assert.Null(rejected.CSharp);
            Assert.True(rejected.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == "actors.ds"),
                $"Expected {code}: {string.Join("; ", rejected.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-owned-before-function-relay-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal));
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
            Assert.Contains("Handle scope checked before qualified relay", output);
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
            throw new TimeoutException("Generated ordinary relay host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated ordinary relay host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
            private static readonly MethodInfo Caller = typeof(Program).Assembly.GetTypes()
                .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                .Single(method => method.Name == "CALLER_METHOD");
            private sealed record Input(bool Prepare = true, int PrepInput = 2, int PrepCleanup = 0,
                int RelayOpen = 1, int RelayInput = 2, int RelayCleanup = 0);

            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static (Dispatcher Dispatcher, Task<int> Task) Start(Input input)
            {
                var arguments = Caller.GetParameters();
                Require(arguments.Length == 2 && arguments[0].ParameterType == typeof(IActorDispatcher), "Handle must retain its scoped dispatcher");
                var message = Activator.CreateInstance(arguments[1].ParameterType, input.Prepare, input.PrepInput,
                    input.PrepCleanup, input.RelayOpen, input.RelayInput, input.RelayCleanup)!;
                var dispatcher = new Dispatcher(message);
                return (dispatcher, (Task<int>)Caller.Invoke(null, [dispatcher, message])!);
            }

            static async Task Main()
            {
                var first = Start(new());
                var second = Start(new(Prepare: false, PrepInput: 0, PrepCleanup: 1));
                await Task.WhenAll(first.Dispatcher.Entered.Task, second.Dispatcher.Entered.Task).WaitAsync(Timeout);
                Require(first.Dispatcher.Calls == 1 && second.Dispatcher.Calls == 1 && !first.Task.IsCompleted && !second.Task.IsCompleted,
                    "each Handle must await its own single Invoke");
                var fault = new InvalidOperationException("second dispatcher fault");
                second.Dispatcher.Result.SetException(fault);
                try { await second.Task.WaitAsync(Timeout); throw new Exception("expected dispatcher fault"); }
                catch (InvalidOperationException observed) { Require(ReferenceEquals(fault, observed), "dispatcher fault identity changed"); }
                Require(!first.Task.IsCompleted, "another dispatcher completed the first Handle");
                first.Dispatcher.Result.SetResult(42);
                Require(await first.Task.WaitAsync(Timeout) == 42, "Handle did not return its dispatcher result");

                await Reject<DivideByZeroException>(new(PrepInput: 0, RelayCleanup: 1));
                await Reject<OverflowException>(new(PrepInput: 0, PrepCleanup: 1, RelayOpen: 0));
                await Reject<OverflowException>(new(PrepCleanup: 1, RelayOpen: 0));
                await Reject<DivideByZeroException>(new(RelayOpen: 0, RelayCleanup: 1));
                await Reject<DivideByZeroException>(new(RelayInput: 0));
                await Reject<OverflowException>(new(RelayInput: 0, RelayCleanup: 1));
                Console.WriteLine("Handle scope checked before qualified relay");
            }

            static async Task Reject<T>(Input input) where T : Exception
            {
                var call = Start(input);
                try { await call.Task.WaitAsync(Timeout); throw new Exception("expected a scoped fault"); }
                catch (T) { }
                Require(call.Dispatcher.Calls == 0, "a scoped fault must prevent Invoke");
            }
        }

        sealed class Dispatcher(object expected) : IActorDispatcher
        {
            public int Calls;
            public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<int> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if (route.Key != "Targets.Worker" || typeof(TResult) != typeof(int) || !ReferenceEquals(message, expected))
                    throw new Exception("qualified relay must preserve the exact route and original message");
                Entered.SetResult();
                return (Task<TResult>)(object)Result.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
