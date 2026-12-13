using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ConditionalOwnedValueTests
{
    private const string Common = """
        module Demo
        type Request { enabled: bool
            firstInput: int
            firstCleanup: int
            expected: int
            secondInput: int
            secondCleanup: int
            backupInput: int
            backupCleanup: int }
        type Output { value: int }
        async fn later(value: int): int { value }
        fn checkFlag(value: bool): bool { value }
        fn identity(value: int): int { value }
        resource Reader(cleanup: int) {
            async read(input: int): int { 84 / await later(input) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Writer(seed: int, cleanup: int) {
            async compute(value: int, expected: int, input: int): int {
                let required = if value == expected { input } else { 0 }
                seed / await later(required)
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        async fn openWriter(divisor: int, cleanup: int): Writer { Writer(168 / await later(divisor), cleanup) }
        actor Worker { Handle(message: Output): int { message.value } }
        """;

    private const string Read = "using reader = Reader(message.firstCleanup) { await reader.read(message.firstInput) }";
    private const string Backup = "using backup = Reader(message.backupCleanup) { await backup.read(message.backupInput) }";

    private const string Selection = """
        if message.enabled {
            let value = using reader = Reader(message.firstCleanup) { await reader.read(message.firstInput) }
            let verified = value
            using writer = await openWriter(verified, message.secondCleanup) {
                await writer.compute(verified, message.expected, message.secondInput)
            }
        } else {
            using backup = Reader(message.backupCleanup) { await backup.read(message.backupInput) }
        }
        """;

    private static string Source(string selection, string output = "output") => Common + $$"""

        actor Caller { Handle(message: Request): int {
            let output = {{selection}}
            await Invoke<Worker>(Output { value = {{output}} })
        } }
        """;

    [Fact]
    public async Task SelectedFinalScopeReturnsOnlyItsImmutableValueToInvoke()
    {
        const string path = "conditional-owned-value.ds";
        var compiled = DSharpCompiler.Compile(Source(Selection), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));

        (string Source, string Code)[] invalid =
        [
            (Source(Selection.Replace("message.enabled", "checkFlag(message.enabled)", StringComparison.Ordinal)), "DS2047"),
            (Source(Selection.Replace("let verified = value", "let verified = identity(value)", StringComparison.Ordinal)), "DS2047"),
            (Source(Selection.Replace("openWriter(verified,", "openWriter(identity(verified),", StringComparison.Ordinal)), "DS2047"),
            (Source(Selection.Replace(Read, "using reader = Reader(0) { reader }", StringComparison.Ordinal)), "DS2041"),
            (Source(Selection.Replace("await reader.read(message.firstInput)", "reader.read(message.firstInput)", StringComparison.Ordinal)), "DS2041"),
            (Source(Selection.Replace("await reader.read(message.firstInput)", "await Invoke<Worker>(Output { value = message.firstInput })", StringComparison.Ordinal)), "DS2047"),
            (Source(Selection.Replace("backup.read(message.backupInput)", "backup.read(verified)", StringComparison.Ordinal)), "DS2007"),
            (Source(Selection, "verified"), "DS2007"),
            (Source(Selection.Replace(Backup, "12", StringComparison.Ordinal)), "DS2047")
        ];
        foreach (var (source, code) in invalid)
        {
            Assert.NotEqual(Source(Selection), source);
            var rejected = DSharpCompiler.Compile(source, path);
            Assert.Null(rejected.CSharp);
            Assert.True(rejected.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code}: {string.Join("; ", rejected.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-conditional-owned-value-");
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
            Assert.Contains("conditional owned values passed", output);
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
            throw new TimeoutException("Generated conditional owned value host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated conditional owned value host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            private sealed record Input(bool Enabled = true, int FirstInput = 2, int FirstCleanup = 0,
                int Expected = 42, int SecondInput = 2, int SecondCleanup = 0, int BackupInput = 7, int BackupCleanup = 0);

            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static Task<int> Start(Dispatcher dispatcher, Input input)
            {
                var actorType = typeof(Program).Assembly.GetTypes().Single(type => type.Name == "__DSharp_Actor_1");
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var message = Activator.CreateInstance(handle.GetParameters()[0].ParameterType, input.Enabled, input.FirstInput,
                    input.FirstCleanup, input.Expected, input.SecondInput, input.SecondCleanup, input.BackupInput, input.BackupCleanup)!;
                return (Task<int>)handle.Invoke(actor, [message])!;
            }

            static async Task Main()
            {
                await Check(new(BackupInput: 0, BackupCleanup: 1), 2);
                await Check(new(FirstInput: 3, Expected: 28, BackupInput: 0, BackupCleanup: 1), 3);
                await Check(new(Enabled: false, FirstInput: 0, FirstCleanup: 1, SecondInput: 0, SecondCleanup: 1), 12);

                await Reject<DivideByZeroException>(new(FirstInput: 0, SecondCleanup: 1));
                await Reject<OverflowException>(new(FirstInput: 0, FirstCleanup: 1));
                await Reject<OverflowException>(new(FirstInput: 85, FirstCleanup: 1, Expected: 0));
                await Reject<DivideByZeroException>(new(FirstInput: 85, Expected: 0, SecondCleanup: 1));
                await Reject<DivideByZeroException>(new(SecondInput: 0));
                await Reject<OverflowException>(new(SecondInput: 0, SecondCleanup: 1));
                await Reject<DivideByZeroException>(new(Enabled: false, BackupInput: 0));
                await Reject<OverflowException>(new(Enabled: false, BackupInput: 0, BackupCleanup: 1));
                Console.WriteLine("conditional owned values passed");
            }

            static async Task Check(Input input, int expected)
            {
                var dispatcher = new Dispatcher(expected);
                var answer = await Start(dispatcher, input).WaitAsync(TimeSpan.FromSeconds(10));
                Require(answer == 42 && dispatcher.Calls == 1, "selected value must reach exactly one Invoke");
            }

            static async Task Reject<T>(Input input) where T : Exception
            {
                var dispatcher = new Dispatcher(expected: -1);
                try
                {
                    await Start(dispatcher, input).WaitAsync(TimeSpan.FromSeconds(10));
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
                    throw new Exception("Invoke must receive the final scope's immutable value");
                return Task.FromResult((TResult)(object)42);
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
