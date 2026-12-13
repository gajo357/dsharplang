using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class MatchedOwnedScopeSelectionTests
{
    private const string Common = """
        module Demo
        type Choice { | Primary(int)
            | Backup(int) }
        type Request { choice: Choice
            fallbackOpen: int
            primaryRead: int
            backupRead: int
            primaryCleanup: int
            backupCleanup: int }
        type Output { value: int }
        fn makeRequest(isPrimary: bool, value: int, fallbackOpen: int, primaryRead: int, backupRead: int,
            primaryCleanup: int, backupCleanup: int): Request {
            let choice = if isPrimary { Choice.Primary(value) } else { Choice.Backup(value) }
            Request { choice = choice
                fallbackOpen = fallbackOpen
                primaryRead = primaryRead
                backupRead = backupRead
                primaryCleanup = primaryCleanup
                backupCleanup = backupCleanup }
        }
        async fn later(value: int): int { value }
        fn identityChoice(choice: Choice): Choice { choice }
        fn pick(value: int): bool { value > 1 }
        fn identity(value: int): int { value }
        resource Primary(seed: int, cleanup: int) {
            async read(divisor: int): int { seed / await later(divisor) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Backup(seed: int, cleanup: int) {
            async read(divisor: int): int { seed / await later(divisor) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openPrimary(divisor: int, cleanup: int): Primary { Primary(84 / divisor, cleanup) }
        async fn openBackup(divisor: int, cleanup: int): Backup { Backup(96 / await later(divisor), cleanup) }
        actor Worker { Handle(message: Output): int { message.value } }
        """;

    private const string BackupScope =
        "using backup = await openBackup(value, message.backupCleanup) { await backup.read(message.backupRead) }";

    private const string Actor = """
        actor Caller { Handle(message: Request): int {
            let output =
                match message.choice {
                    Choice.Primary(value) when value > 1 =>
                        using primary = openPrimary(value, message.primaryCleanup) { await primary.read(message.primaryRead) }
                    Choice.Primary(value) =>
                        using fallback = await openBackup(message.fallbackOpen, message.backupCleanup) { await fallback.read(value) }
                    Choice.Backup(value) => using backup = await openBackup(value, message.backupCleanup) { await backup.read(message.backupRead) }
                }
            await Invoke<Worker>(Output { value = output })
        } }
        """;

    [Fact]
    public async Task ActorMatchesImmutablePayloadAndCompletesOnlyTheSelectedOwnedScope()
    {
        const string path = "matched-owned-scope.ds";
        var missingArm = Actor.Replace("Choice.Backup(value) => " + BackupScope, "", StringComparison.Ordinal);
        (string Source, string Code)[] invalid =
        [
            (Actor.Replace("match message.choice", "match identityChoice(message.choice)", StringComparison.Ordinal), "DS2047"),
            (Actor.Replace("when value > 1", "when pick(value)", StringComparison.Ordinal), "DS2047"),
            (Actor.Replace(BackupScope, "8", StringComparison.Ordinal), "DS2047"),
            (Actor.Replace("openPrimary(value,", "openPrimary(identity(value),", StringComparison.Ordinal), "DS2047"),
            (Actor.Replace("await primary.read(message.primaryRead)", "primary", StringComparison.Ordinal), "DS2041"),
            (Actor.Replace("await primary.read(message.primaryRead)", "await Invoke<Worker>(Output { value = message.primaryRead })", StringComparison.Ordinal), "DS2047"),
            (Actor.Replace("value = output", "value = value", StringComparison.Ordinal), "DS2007"),
            (missingArm, "DS2020")
        ];
        foreach (var (source, code) in invalid)
        {
            Assert.NotEqual(Actor, source);
            var rejected = DSharpCompiler.Compile(Common + "\n" + source, path);
            Assert.Null(rejected.CSharp);
            Assert.True(rejected.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} for the matched scope: {string.Join("; ", rejected.Diagnostics)}");
        }

        var compiled = DSharpCompiler.Compile(Common + "\n" + Actor, path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-matched-owned-scopes-");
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
            Assert.Contains("matched owned scopes passed", output);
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
            throw new TimeoutException("Generated matched scope host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated matched scope host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            private sealed record Input(bool IsPrimary, int Value, int FallbackOpen = 2,
                int PrimaryRead = 3, int BackupRead = 4, int PrimaryCleanup = 0, int BackupCleanup = 0);

            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static Task<int> Start(Dispatcher dispatcher, Input input)
            {
                var allTypes = typeof(Program).Assembly.GetTypes();
                var actorType = allTypes.Single(type => type.Name == "__DSharp_Actor_1");
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var makeRequest = allTypes.SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    .Single(method => method.Name == "makeRequest");
                var message = makeRequest.Invoke(null, [input.IsPrimary, input.Value, input.FallbackOpen,
                    input.PrimaryRead, input.BackupRead, input.PrimaryCleanup, input.BackupCleanup]);
                return (Task<int>)handle.Invoke(actor, [message])!;
            }

            static async Task Main()
            {
                await Check(new(true, 2, FallbackOpen: 0, BackupRead: 0, BackupCleanup: 1), 14);
                await Check(new(true, 1, PrimaryRead: 0, BackupRead: 0, PrimaryCleanup: 1), 48);
                await Check(new(false, 3, FallbackOpen: 0, PrimaryRead: 0, PrimaryCleanup: 1), 8);

                await Reject<DivideByZeroException>(new(true, 1, FallbackOpen: 0, BackupCleanup: 1));
                await Reject<DivideByZeroException>(new(false, 0, BackupCleanup: 1));
                await Reject<DivideByZeroException>(new(true, 2, PrimaryRead: 0));
                await Reject<OverflowException>(new(true, 2, PrimaryCleanup: 1));
                await Reject<OverflowException>(new(false, 3, BackupRead: 0, BackupCleanup: 1));
                Console.WriteLine("matched owned scopes passed");
            }

            static async Task Check(Input input, int expected)
            {
                var dispatcher = new Dispatcher(expected);
                var result = await Start(dispatcher, input).WaitAsync(TimeSpan.FromSeconds(10));
                Require(result == 42 && dispatcher.Calls == 1, "only the selected factory and scope should run");
            }

            static async Task Reject<T>(Input input) where T : Exception
            {
                var dispatcher = new Dispatcher(expected: -1);
                try
                {
                    await Start(dispatcher, input).WaitAsync(TimeSpan.FromSeconds(10));
                    throw new Exception("expected a selected acquisition, read or release fault");
                }
                catch (T) { }
                Require(dispatcher.Calls == 0, "a selected scope fault must prevent Invoke");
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
                    throw new Exception("Invoke must receive the selected scope's result");
                return Task.FromResult((TResult)(object)42);
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
