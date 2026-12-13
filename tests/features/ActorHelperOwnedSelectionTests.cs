using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorHelperOwnedSelectionTests
{
    private const string Common = """
        module Demo
        type Choice { | Primary(int)
            | Backup(int) }
        type Request { enabled: bool
            choice: Choice
            primaryOpen: int
            backupOpen: int
            readInput: int
            primaryCleanup: int
            backupCleanup: int }
        type Output { value: int }
        fn makeRequest(enabled: bool, primaryCase: bool, divisor: int, primaryOpen: int,
            backupOpen: int, readInput: int, primaryCleanup: int, backupCleanup: int): Request {
            let choice = if primaryCase { Choice.Primary(divisor) } else { Choice.Backup(divisor) }
            Request { enabled = enabled
                choice = choice
                primaryOpen = primaryOpen
                backupOpen = backupOpen
                readInput = readInput
                primaryCleanup = primaryCleanup
                backupCleanup = backupCleanup }
        }
        async fn later(value: int): int { value }
        fn checkFlag(value: bool): bool { value }
        fn checkGuard(value: int): bool { value > 0 }
        fn identity(value: int): int { value }
        resource Reader(seed: int, cleanup: int) {
            async read(input: int): int { seed / await later(input) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        async fn openPrimary(divisor: int, factor: int, cleanup: int): Reader { Reader(84 / await later(divisor) / factor, cleanup) }
        fn openBackup(divisor: int, factor: int, cleanup: int): Reader { Reader(96 / divisor / factor, cleanup) }
        actor Worker { Handle(message: Output): int { message.value } }
        """;

    private const string BackupScope =
        "using backup = openBackup(divisor, factor, message.backupCleanup) { await backup.read(message.readInput) }";

    private const string Conditional = """
        if message.enabled {
            using primary = await openPrimary(message.primaryOpen, factor, message.primaryCleanup) { await primary.read(message.readInput) }
        } else {
            using backup = openBackup(message.backupOpen, factor, message.backupCleanup) { await backup.read(message.readInput) }
        }
        """;

    private const string Matched = """
        match message.choice {
            Choice.Primary(divisor) when divisor > 0 =>
                using primary = await openPrimary(divisor, factor, message.primaryCleanup) { await primary.read(message.readInput) }
            Choice.Primary(divisor) =>
                using fallback = openBackup(message.backupOpen, factor, message.backupCleanup) { await fallback.read(divisor) }
            Choice.Backup(divisor) => using backup = openBackup(divisor, factor, message.backupCleanup) { await backup.read(message.readInput) }
        }
        """;

    private static string Handler(string name, string selection, string output = "value",
        string handle = "await send(2, message)") => $$"""
        actor {{name}} {
            async send(factor: int, message: Request): int {
                let value = {{selection}}
                await Invoke<Worker>(Output { value = {{output}} })
            }
            Handle(message: Request): int { {{handle}} }
        }
        """;

    [Fact]
    public async Task DirectlyAwaitedHelperSelectsAndReleasesOnlyItsCheckedScope()
    {
        const string path = "actor-helper-owned-selection.ds";
        var source = Common + "\n" + Handler("ConditionalCaller", Conditional) + "\n" + Handler("MatchedCaller", Matched);
        var compiled = DSharpCompiler.Compile(source, path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        Assert.All(new[] { "ConditionalCaller", "MatchedCaller" }, name =>
            Assert.True(Assert.Single(compiled.Actors, actor => actor.Name == name).RequiresDispatcher));

        (string Handler, string Code)[] invalid =
        [
            (Handler("Caller", Conditional.Replace("message.enabled", "checkFlag(message.enabled)", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched.Replace("when divisor > 0", "when checkGuard(divisor)", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched.Replace("openPrimary(divisor,", "openPrimary(identity(divisor),", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched.Replace("Choice.Backup(divisor) => " + BackupScope, "", StringComparison.Ordinal)), "DS2020"),
            (Handler("Caller", Matched.Replace(BackupScope, "6", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched.Replace("await primary.read(message.readInput)", "primary", StringComparison.Ordinal)), "DS2041"),
            (Handler("Caller", Conditional.Replace("await primary.read(message.readInput)", "await Invoke<Worker>(Output { value = message.readInput })", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched, output: "divisor"), "DS2007"),
            (Handler("Caller", Conditional, handle: "await send(identity(2), message)"), "DS2047"),
            (Handler("Caller", Conditional.Replace("if message.enabled {", "if message.enabled {\nlet prior = message.primaryOpen", StringComparison.Ordinal)), "DS2047")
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

        var directory = Directory.CreateTempSubdirectory("dsharp-helper-owned-selection-");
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
            Assert.Contains("actor helper owned selections passed", output);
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
            throw new TimeoutException("Generated helper owned selection host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated helper owned selection host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            private sealed record Input(bool Enabled = true, bool PrimaryCase = true, int Divisor = 2, int PrimaryOpen = 2,
                int BackupOpen = 2, int ReadInput = 3, int PrimaryCleanup = 0, int BackupCleanup = 0);

            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static Task<int> Start(bool match, Dispatcher dispatcher, Input input)
            {
                var types = typeof(Program).Assembly.GetTypes();
                var actorType = types.Single(type => type.Name == (match ? "__DSharp_Actor_2" : "__DSharp_Actor_1"));
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var makeRequest = types.SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    .Single(method => method.Name == "makeRequest");
                var message = makeRequest.Invoke(null, [input.Enabled, input.PrimaryCase, input.Divisor, input.PrimaryOpen,
                    input.BackupOpen, input.ReadInput, input.PrimaryCleanup, input.BackupCleanup]);
                return (Task<int>)handle.Invoke(actor, [message])!;
            }

            static async Task Main()
            {
                await Check(false, new(BackupOpen: 0, BackupCleanup: 1), 7);
                await Check(false, new(Enabled: false, PrimaryOpen: 0, PrimaryCleanup: 1), 8);
                await Check(true, new(BackupOpen: 0, BackupCleanup: 1), 7);
                await Check(true, new(Divisor: -2, ReadInput: 0, PrimaryCleanup: 1), -12);
                await Check(true, new(PrimaryCase: false, ReadInput: 4, PrimaryCleanup: 1), 6);

                await Reject<DivideByZeroException>(false, new(PrimaryOpen: 0, PrimaryCleanup: 1));
                await Reject<DivideByZeroException>(false, new(Enabled: false, BackupOpen: 0, BackupCleanup: 1));
                await Reject<DivideByZeroException>(false, new(ReadInput: 0));
                await Reject<OverflowException>(false, new(ReadInput: 0, PrimaryCleanup: 1));
                await Reject<DivideByZeroException>(true, new(PrimaryCase: false, Divisor: 0, BackupCleanup: 1));
                await Reject<OverflowException>(true, new(Divisor: 0, BackupCleanup: 1));
                await Reject<OverflowException>(true, new(PrimaryCase: false, ReadInput: 0, BackupCleanup: 1));
                Console.WriteLine("actor helper owned selections passed");
            }

            static async Task Check(bool match, Input input, int expected)
            {
                var dispatcher = new Dispatcher(expected);
                var result = await Start(match, dispatcher, input).WaitAsync(TimeSpan.FromSeconds(10));
                Require(result == 42 && dispatcher.Calls == 1, "selected scope must reach one Invoke through Handle");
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
                Require(dispatcher.Calls == 0, "a fault in the helper scope must prevent Invoke");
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
                    throw new Exception("Invoke must receive the selected scope's immutable result");
                return Task.FromResult((TResult)(object)42);
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
