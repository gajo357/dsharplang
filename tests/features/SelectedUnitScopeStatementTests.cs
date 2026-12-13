using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class SelectedUnitScopeStatementTests
{
    private const string Common = """
        module Demo
        type Work { | Write(int)
            | Skip }
        type Request { enabled: bool
            work: Work
            acquisition: int
            input: int
            cleanup: int
            nextInput: int }
        fn makeRequest(enabled: bool, skip: bool, value: int, acquisition: int,
            input: int, cleanup: int, nextInput: int): Request {
            let work = if skip { Work.Skip } else { Work.Write(value) }
            Request { enabled = enabled
                work = work
                acquisition = acquisition
                input = input
                cleanup = cleanup
                nextInput = nextInput }
        }
        fn checkFlag(value: bool): bool { value }
        fn positive(value: int): bool { value > 0 }
        fn unrelated(): Unit { () }
        async fn later(value: int): int { value }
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
        fn openWriter(divisor: int, cleanup: int): Writer { Writer(84 / divisor, cleanup) }
        async fn openBackup(divisor: int, cleanup: int): Writer { Writer(96 / await later(divisor), cleanup) }
        actor Worker { Handle(message: Request): int { message.input } }
        actor Signal { Handle(message: Request): Unit { () } }
        """;

    private const string Conditional = """
        if message.enabled {
            using writer = openWriter(message.acquisition, message.cleanup) { await writer.write(message.input) }
        } else { () }
        """;

    private const string Matched = """
        match message.work {
            Work.Write(value) when value > 0 =>
                using writer = openWriter(message.acquisition, message.cleanup) { await writer.write(value) }
            Work.Write(value) =>
                using backup = await openBackup(value, message.cleanup) { await backup.write(message.input) }
            Work.Skip => ()
        }
        """;

    private static string Handler(string name, string statement, string nextInput = "message.nextInput") =>
        $$"""
        actor {{name}} { Handle(message: Request): int {
            {{statement}}
            using next = Writer(21, 0) { await next.write({{nextInput}}) }
            await Invoke<Worker>(message)
        } }
        """;

    [Fact]
    public async Task UnitSelectionsFinishCheckedScopesBeforeTheNextStatementAndInvoke()
    {
        const string path = "selected-unit-scope-statement.ds";
        var conditional = Handler("ConditionalCaller", Conditional);
        var matched = Handler("MatchedCaller", Matched);
        var checks = new[] { conditional, matched }.Select(handler => DSharpCompiler.Compile(Common + "\n" + handler, path)).ToArray();
        Assert.True(checks.All(check => check.CSharp is not null && check.RequiresRuntime),
            string.Join(" | ", checks.Select(check => string.Join("; ", check.Diagnostics))));

        (string Handler, string Code)[] invalid =
        [
            (Handler("Caller", Conditional.Replace("message.enabled", "checkFlag(message.enabled)", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", "if message.enabled { () } else { () }"), "DS2047"),
            (Handler("Caller", Conditional.Replace("else { () }", "else { unrelated() }", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Conditional.Replace("await writer.write(message.input)", "writer.write(message.input)", StringComparison.Ordinal)), "DS2041"),
            (Handler("Caller", Conditional.Replace("await writer.write(message.input)", "await Invoke<Signal>(message)", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched.Replace("value > 0", "positive(value)", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched.Replace("message.acquisition,", "value / 2,", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched.Replace("Work.Skip => ()", "", StringComparison.Ordinal)), "DS2020"),
            (Handler("Caller", Matched, "value"), "DS2007")
        ];
        foreach (var (handler, code) in invalid)
        {
            var rejected = DSharpCompiler.Compile(Common + "\n" + handler, path);
            Assert.Null(rejected.CSharp);
            Assert.Contains(rejected.Diagnostics, diagnostic => diagnostic.Code == code && diagnostic.Path == path);
        }

        var compiled = DSharpCompiler.Compile(Common + "\n" + conditional + "\n" + matched, path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-selected-unit-scopes-");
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
            Assert.Contains("selected Unit scopes passed", output);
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
            throw new TimeoutException("Generated Unit selection host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated Unit selection host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            private sealed record Input(bool Enabled = true, bool Skip = false, int Value = 2,
                int Acquisition = 2, int OperationInput = 3, int Cleanup = 0, int NextInput = 1);

            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static Task<int> Start(bool match, Dispatcher dispatcher, Input input)
            {
                var types = typeof(Program).Assembly.GetTypes();
                var actorType = types.Single(type => type.Name == (match ? "__DSharp_Actor_3" : "__DSharp_Actor_2"));
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var makeRequest = types.SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    .Single(method => method.Name == "makeRequest");
                var message = makeRequest.Invoke(null, [input.Enabled, input.Skip, input.Value,
                    input.Acquisition, input.OperationInput, input.Cleanup, input.NextInput]);
                return (Task<int>)handle.Invoke(actor, [message])!;
            }

            static async Task Main()
            {
                await Check(false, new());
                await Check(false, new(Enabled: false, Acquisition: 0, OperationInput: 0, Cleanup: 1));
                await Check(true, new(OperationInput: 0));
                await Check(true, new(Value: -2, Acquisition: 0));
                await Check(true, new(Skip: true, Acquisition: 0, OperationInput: 0, Cleanup: 1));

                await Reject<DivideByZeroException>(false, new(Acquisition: 0, Cleanup: 1));
                await Reject<OverflowException>(false, new(OperationInput: 0, Cleanup: 1));
                await Reject<DivideByZeroException>(true, new(Value: 0, Cleanup: 1));
                await Reject<DivideByZeroException>(true, new(Value: -2, OperationInput: 0));
                await Reject<OverflowException>(true, new(Cleanup: 1, NextInput: 0));
                await Reject<DivideByZeroException>(true, new(Skip: true, Acquisition: 0, Cleanup: 1, NextInput: 0));
                Console.WriteLine("selected Unit scopes passed");
            }

            static async Task Check(bool match, Input input)
            {
                var dispatcher = new Dispatcher();
                Require(await Start(match, dispatcher, input).WaitAsync(TimeSpan.FromSeconds(10)) == 42 && dispatcher.Calls == 1,
                    "selected work and the next scope must finish before one Invoke");
            }

            static async Task Reject<T>(bool match, Input input) where T : Exception
            {
                var dispatcher = new Dispatcher();
                try
                {
                    await Start(match, dispatcher, input).WaitAsync(TimeSpan.FromSeconds(10));
                    throw new Exception("expected a scope fault before Invoke");
                }
                catch (T) { }
                Require(dispatcher.Calls == 0, "a scope fault must prevent Invoke");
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
