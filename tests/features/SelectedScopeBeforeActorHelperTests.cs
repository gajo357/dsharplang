using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class SelectedScopeBeforeActorHelperTests
{
    private const string Common = """
        module Demo
        type Work { | Run(int)
            | Skip }
        type Request { enabled: bool
            work: Work
            firstOpen: int
            firstInput: int
            firstCleanup: int
            secondOpen: int
            secondInput: int
            secondCleanup: int }
        type Output { value: int }
        fn makeRequest(enabled: bool, run: bool, divisor: int, firstOpen: int, firstInput: int,
            firstCleanup: int, secondOpen: int, secondInput: int, secondCleanup: int): Request {
            let work = if run { Work.Run(divisor) } else { Work.Skip }
            Request { enabled = enabled
                work = work
                firstOpen = firstOpen
                firstInput = firstInput
                firstCleanup = firstCleanup
                secondOpen = secondOpen
                secondInput = secondInput
                secondCleanup = secondCleanup }
        }
        async fn later(value: int): int { value }
        fn flag(value: bool): bool { value }
        fn positive(value: int): bool { value > 0 }
        fn identity(value: int): int { value }
        fn unrelated(): Unit { () }
        resource Connection(seed: int, cleanup: int) {
            async write(input: int): Unit {
                let checked = seed / await later(input)
                ()
            }
            async read(input: int): int { seed / await later(input) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openFirst(divisor: int, cleanup: int): Connection { Connection(84 / divisor, cleanup) }
        async fn openSecond(divisor: int, factor: int, cleanup: int): Connection {
            Connection(84 / await later(divisor) / factor, cleanup)
        }
        actor Worker { Handle(message: Output): int { message.value } }
        """;

    private const string Conditional = """
        if message.enabled {
            using first = openFirst(message.firstOpen, message.firstCleanup) { await first.write(message.firstInput) }
        } else { () }
        """;

    private const string Matched = """
        match message.work {
            Work.Run(divisor) when divisor > 0 => using first = openFirst(divisor, message.firstCleanup) { await first.write(message.firstInput) }
            Work.Run(_) => ()
            Work.Skip => ()
        }
        """;

    private static string Handler(string name, string prefix, string relay = "await send(2, message)") => $$"""
        actor {{name}} {
            async send(factor: int, message: Request): int {
                let value = using second = await openSecond(message.secondOpen, factor, message.secondCleanup) { await second.read(message.secondInput) }
                await Invoke<Worker>(Output { value = value })
            }
            Handle(message: Request): int {
                {{prefix}}
                {{relay}}
            }
        }
        """;

    [Fact]
    public async Task HandleSelectsOptionalOwnedWorkBeforeStartingTheHelperScope()
    {
        const string path = "selected-scope-before-actor-helper.ds";
        var source = Common + "\n" + Handler("ConditionalCaller", Conditional) + "\n" + Handler("MatchedCaller", Matched);
        var compiled = DSharpCompiler.Compile(source, path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        Assert.All(new[] { "ConditionalCaller", "MatchedCaller" }, name =>
            Assert.True(Assert.Single(compiled.Actors, actor => actor.Name == name).RequiresDispatcher));

        (string Handler, string Code)[] invalid =
        [
            (Handler("Caller", Conditional.Replace("message.enabled", "flag(message.enabled)", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched.Replace("when divisor > 0", "when positive(divisor)", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched.Replace("openFirst(divisor,", "openFirst(identity(divisor),", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched.Replace("Work.Skip => ()", "", StringComparison.Ordinal)), "DS2020"),
            (Handler("Caller", "if message.enabled { () } else { () }"), "DS2047"),
            (Handler("Caller", Conditional.Replace("else { () }", "else { unrelated() }", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Conditional.Replace("await first.write", "first.write", StringComparison.Ordinal)), "DS2041"),
            (Handler("Caller", Conditional, "await send(identity(2), message)"), "DS2047"),
            (Handler("Caller", Matched, "await send(divisor, message)"), "DS2007"),
            (Handler("Caller", "using first = Connection(1, 0) { await send(2, message) }", relay: ""), "DS2047")
        ];
        foreach (var (handler, code) in invalid)
        {
            Assert.NotEqual(Handler("Caller", Conditional), handler);
            Assert.NotEqual(Handler("Caller", Matched), handler);
            var rejected = DSharpCompiler.Compile(Common + "\n" + handler, path);
            Assert.Null(rejected.CSharp);
            Assert.True(rejected.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code}: {string.Join("; ", rejected.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-selected-scope-before-helper-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), Host);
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
            Assert.Contains("selected scope before helper passed", output);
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
            throw new TimeoutException("Generated selected scope host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated selected scope host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            private sealed record Input(bool Enabled = true, bool Run = true, int Divisor = 2,
                int FirstOpen = 2, int FirstInput = 1, int FirstCleanup = 0,
                int SecondOpen = 1, int SecondInput = 2, int SecondCleanup = 0);

            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static Task<int> Start(bool match, Dispatcher dispatcher, Input input)
            {
                var types = typeof(Program).Assembly.GetTypes();
                var actorType = types.Single(type => type.Name == (match ? "__DSharp_Actor_2" : "__DSharp_Actor_1"));
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var makeRequest = types.SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    .Single(method => method.Name == "makeRequest");
                var message = makeRequest.Invoke(null, [input.Enabled, input.Run, input.Divisor, input.FirstOpen,
                    input.FirstInput, input.FirstCleanup, input.SecondOpen, input.SecondInput, input.SecondCleanup]);
                return (Task<int>)handle.Invoke(actor, [message])!;
            }

            static async Task Main()
            {
                var skipped = new Input(FirstOpen: 0, FirstInput: 0, FirstCleanup: 1);
                await Check(false, new(), 21);
                await Check(false, skipped with { Enabled = false, SecondInput = 3 }, 14);
                await Check(true, new(FirstOpen: 0), 21);
                await Check(true, skipped with { Divisor = 0, SecondInput = 3 }, 14);
                await Check(true, skipped with { Run = false }, 21);

                await Reject<DivideByZeroException>(false, new(FirstOpen: 0, FirstCleanup: 1));
                await Reject<DivideByZeroException>(false, new(FirstInput: 0, SecondCleanup: 1));
                await Reject<OverflowException>(false, new(FirstCleanup: 1, SecondOpen: 0));
                await Reject<DivideByZeroException>(false, skipped with { Enabled = false, SecondOpen = 0, SecondCleanup = 1 });
                await Reject<OverflowException>(true, new(FirstInput: 0, FirstCleanup: 1, SecondOpen: 0));
                await Reject<OverflowException>(true, skipped with { Run = false, SecondInput = 0, SecondCleanup = 1 });
                await Reject<DivideByZeroException>(true, new(SecondInput: 0));
                Console.WriteLine("selected scope before helper passed");
            }

            static async Task Check(bool match, Input input, int expected)
            {
                var dispatcher = new Dispatcher(expected);
                var result = await Start(match, dispatcher, input).WaitAsync(TimeSpan.FromSeconds(10));
                Require(result == 42 && dispatcher.Calls == 1, "completed Handle and helper scopes must reach one Invoke");
            }

            static async Task Reject<T>(bool match, Input input) where T : Exception
            {
                var dispatcher = new Dispatcher(expected: -1);
                try
                {
                    await Start(match, dispatcher, input).WaitAsync(TimeSpan.FromSeconds(10));
                    throw new Exception("expected an acquisition, operation or release fault");
                }
                catch (T) { }
                Require(dispatcher.Calls == 0, "a scope fault must prevent Invoke");
            }
        }

        sealed class Dispatcher(int expected) : IActorDispatcher
        {
            public int Calls;

            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if (route.Key != "Demo.Worker" || typeof(TResult) != typeof(int) ||
                    (int)message!.GetType().GetProperty("value")!.GetValue(message)! != expected)
                    throw new Exception("Invoke must receive the helper's scoped result");
                return Task.FromResult((TResult)(object)42);
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
