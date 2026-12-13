using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ConditionalScopeSequenceTests
{
    private const string Common = """
        module Demo
        type Request { enabled: bool
            firstOpen: int
            firstInput: int
            firstCleanup: int
            secondOpen: int
            secondInput: int
            secondCleanup: int }
        async fn later(value: int): int { value }
        fn checkFlag(value: bool): bool { value }
        fn identity(value: int): int { value }
        fn unrelated(): Unit { () }
        resource Writer(seed: int, cleanup: int) {
            async write(input: int): Unit {
                let checked = seed / await later(input)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openFirst(divisor: int, cleanup: int): Writer { Writer(84 / divisor, cleanup) }
        async fn openSecond(divisor: int, cleanup: int): Writer { Writer(96 / await later(divisor), cleanup) }
        actor Worker { Handle(message: Request): int { message.firstInput } }
        actor Signal { Handle(message: Request): Unit { () } }
        """;

    private const string Scopes = """
        using first = openFirst(message.firstOpen, message.firstCleanup) {
            await first.write(message.firstInput)
        }
        using second = await openSecond(message.secondOpen, message.secondCleanup) {
            await second.write(message.secondInput)
        }
        """;

    private static string ThenSelection(string scopes) => $$"""
        if message.enabled {
            {{scopes}}
            ()
        } else { () }
        """;

    private static string ElseSelection(string scopes) => $$"""
        if message.enabled { () } else {
            {{scopes}}
        }
        """;

    private static string Handler(string name, string selection) => $$"""
        actor {{name}} { Handle(message: Request): int {
            {{selection}}
            await Invoke<Worker>(message)
        } }
        """;

    [Fact]
    public async Task SelectedConditionalBranchReleasesEachScopeBeforeStartingTheNext()
    {
        const string path = "conditional-scope-sequence.ds";
        var thenSelection = ThenSelection(Scopes);
        var elseSelection = ElseSelection(Scopes);
        var compiled = DSharpCompiler.Compile(Common + "\n" + Handler("ThenCaller", thenSelection) + "\n" +
            Handler("ElseCaller", elseSelection), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));

        (string Selection, string Code)[] invalid =
        [
            (thenSelection.Replace("message.enabled", "checkFlag(message.enabled)", StringComparison.Ordinal), "DS2047"),
            (ThenSelection(Scopes.Replace("using second", "unrelated()\nusing second", StringComparison.Ordinal)), "DS2047"),
            (ThenSelection(Scopes.Replace("message.secondOpen", "identity(message.secondOpen)", StringComparison.Ordinal)), "DS2047"),
            (ThenSelection(Scopes.Replace("await first.write(message.firstInput)", "first.write(message.firstInput)", StringComparison.Ordinal)), "DS2041"),
            (ThenSelection(Scopes.Replace("await first.write(message.firstInput)", "await Invoke<Signal>(message)", StringComparison.Ordinal)), "DS2047"),
            (ElseSelection(Scopes.Replace("message.secondInput", "first", StringComparison.Ordinal)), "DS2007"),
            ("let ignored = " + thenSelection, "DS2047"),
            ("if message.enabled { () } else { () }", "DS2047")
        ];
        foreach (var (selection, code) in invalid)
        {
            Assert.NotEqual(thenSelection, selection);
            Assert.NotEqual(elseSelection, selection);
            var rejected = DSharpCompiler.Compile(Common + "\n" + Handler("Caller", selection), path);
            Assert.Null(rejected.CSharp);
            Assert.Contains(rejected.Diagnostics, diagnostic => diagnostic.Code == code && diagnostic.Path == path);
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-conditional-scope-sequence-");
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
            Assert.Contains("conditional scope sequences passed", output);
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
            throw new TimeoutException("Generated conditional scope sequence host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated conditional scope sequence host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            private sealed record Input(bool Enabled = true, int FirstOpen = 2, int FirstInput = 3,
                int FirstCleanup = 0, int SecondOpen = 4, int SecondInput = 2, int SecondCleanup = 0);

            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static Task<int> Start(bool scopesInElse, Dispatcher dispatcher, Input input)
            {
                var actorType = typeof(Program).Assembly.GetTypes()
                    .Single(type => type.Name == (scopesInElse ? "__DSharp_Actor_3" : "__DSharp_Actor_2"));
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var message = Activator.CreateInstance(handle.GetParameters()[0].ParameterType, input.Enabled,
                    input.FirstOpen, input.FirstInput, input.FirstCleanup, input.SecondOpen, input.SecondInput, input.SecondCleanup)!;
                return (Task<int>)handle.Invoke(actor, [message])!;
            }

            static async Task Main()
            {
                var poisoned = new Input(FirstOpen: 0, FirstInput: 0, FirstCleanup: 1,
                    SecondOpen: 0, SecondInput: 0, SecondCleanup: 1);
                await Check(false, new());
                await Check(false, poisoned with { Enabled = false });
                await Check(true, new(Enabled: false));
                await Check(true, poisoned);

                await Reject<DivideByZeroException>(false, new(FirstOpen: 0, FirstCleanup: 1));
                await Reject<DivideByZeroException>(false, new(FirstInput: 0, SecondCleanup: 1));
                await Reject<OverflowException>(false, new(FirstCleanup: 1, SecondOpen: 0));
                await Reject<OverflowException>(false, new(FirstInput: 0, FirstCleanup: 1, SecondOpen: 0));
                await Reject<DivideByZeroException>(true, new(Enabled: false, SecondOpen: 0, SecondCleanup: 1));
                await Reject<DivideByZeroException>(true, new(Enabled: false, SecondInput: 0));
                await Reject<OverflowException>(true, new(Enabled: false, SecondInput: 0, SecondCleanup: 1));
                Console.WriteLine("conditional scope sequences passed");
            }

            static async Task Check(bool scopesInElse, Input input)
            {
                var dispatcher = new Dispatcher();
                var answer = await Start(scopesInElse, dispatcher, input).WaitAsync(TimeSpan.FromSeconds(10));
                Require(answer == 42 && dispatcher.Calls == 1, "completed branch must reach exactly one Invoke");
            }

            static async Task Reject<T>(bool scopesInElse, Input input) where T : Exception
            {
                var dispatcher = new Dispatcher();
                try
                {
                    await Start(scopesInElse, dispatcher, input).WaitAsync(TimeSpan.FromSeconds(10));
                    throw new Exception("expected an acquisition, operation or release fault");
                }
                catch (T) { }
                Require(dispatcher.Calls == 0, "a failed scope must prevent Invoke");
            }
        }

        sealed class Dispatcher : IActorDispatcher
        {
            public int Calls;

            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                if (route.Key != "Demo.Worker" || typeof(TResult) != typeof(int)) throw new Exception("unexpected Invoke");
                Calls++;
                return Task.FromResult((TResult)(object)42);
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
