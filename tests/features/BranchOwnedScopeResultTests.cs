using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class BranchOwnedScopeResultTests
{
    private const string Common = """
        module Demo
        type Request { enabled: bool
            firstInput: int
            firstCleanup: int
            expected: int
            secondInput: int
            secondCleanup: int }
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
            async write(value: int, expected: int, input: int): Unit {
                let required = if value == expected { input } else { 0 }
                let checked = seed / await later(required)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        async fn openWriter(divisor: int, cleanup: int): Writer { Writer(96 / await later(divisor), cleanup) }
        actor Worker { Handle(message: Request): int { message.expected } }
        """;

    private const string Read = """
        using reader = Reader(message.firstCleanup) { await reader.read(message.firstInput) }
        """;

    private const string Selection = """
        if message.enabled {
            let value = using reader = Reader(message.firstCleanup) { await reader.read(message.firstInput) }
            let verified = value
            using writer = await openWriter(verified, message.secondCleanup) {
                await writer.write(verified, message.expected, message.secondInput)
            }
            ()
        } else { () }
        """;

    private static string Source(string selection, string message = "message") =>
        Common + $$"""

        actor Caller { Handle(message: Request): int {
            {{selection}}
            await Invoke<Worker>({{message}})
        } }
        """;

    [Fact]
    public async Task BranchLocalUsesTheReleasedFirstScopesResultToOpenAndOperateTheSecond()
    {
        const string path = "branch-owned-scope-result.ds";
        var compiled = DSharpCompiler.Compile(Source(Selection), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));

        (string Source, string Code)[] invalid =
        [
            (Source(Selection.Replace("message.enabled", "checkFlag(message.enabled)", StringComparison.Ordinal)), "DS2047"),
            (Source(Selection.Replace("let verified = value", "let verified = identity(value)", StringComparison.Ordinal)), "DS2047"),
            (Source(Selection.Replace(Read, "using reader = Reader(0) { reader }", StringComparison.Ordinal)), "DS2041"),
            (Source(Selection.Replace("await reader.read(message.firstInput)", "reader.read(message.firstInput)", StringComparison.Ordinal)), "DS2041"),
            (Source(Selection.Replace("await reader.read(message.firstInput)", "await Invoke<Worker>(message)", StringComparison.Ordinal)), "DS2047"),
            (Source(Selection.Replace("else { () }", "else { let escaped = verified\n () }", StringComparison.Ordinal)), "DS2007"),
            (Source(Selection, "verified"), "DS2007"),
            (Source("let ignored = " + Selection), "DS2047")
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

        var directory = Directory.CreateTempSubdirectory("dsharp-branch-owned-result-");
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
            Assert.Contains("branch-owned scope result passed", output);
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
            throw new TimeoutException("Generated branch-owned result host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated branch-owned result host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            private sealed record Input(bool Enabled = true, int FirstInput = 2, int FirstCleanup = 0,
                int Expected = 42, int SecondInput = 2, int SecondCleanup = 0);

            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static Task<int> Start(Dispatcher dispatcher, Input input)
            {
                var actorType = typeof(Program).Assembly.GetTypes().Single(type => type.Name == "__DSharp_Actor_1");
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var message = Activator.CreateInstance(handle.GetParameters().Single().ParameterType,
                    input.Enabled, input.FirstInput, input.FirstCleanup, input.Expected, input.SecondInput, input.SecondCleanup)!;
                return (Task<int>)handle.Invoke(actor, [message])!;
            }

            static async Task Main()
            {
                await Check(new());
                await Check(new(FirstInput: 4, Expected: 21));
                await Check(new(Enabled: false, FirstInput: 0, FirstCleanup: 1, SecondInput: 0, SecondCleanup: 1));

                await Reject<DivideByZeroException>(new(FirstInput: 0));
                await Reject<OverflowException>(new(FirstInput: 0, FirstCleanup: 1));
                await Reject<OverflowException>(new(FirstInput: 100, FirstCleanup: 1));
                await Reject<DivideByZeroException>(new(FirstInput: 100, SecondCleanup: 1));
                await Reject<DivideByZeroException>(new(Expected: 21));
                await Reject<OverflowException>(new(SecondInput: 0, SecondCleanup: 1));
                Console.WriteLine("branch-owned scope result passed");
            }

            static async Task Check(Input input)
            {
                var dispatcher = new Dispatcher(input.Expected);
                Require(await Start(dispatcher, input).WaitAsync(TimeSpan.FromSeconds(10)) == input.Expected && dispatcher.Calls == 1,
                    "both dependent scopes must finish before the handler's one Invoke");
            }

            static async Task Reject<T>(Input input) where T : Exception
            {
                var dispatcher = new Dispatcher(input.Expected);
                try
                {
                    await Start(dispatcher, input).WaitAsync(TimeSpan.FromSeconds(10));
                    throw new Exception("expected a scope fault before Invoke");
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
                if (route.Key != "Demo.Worker" || typeof(TResult) != typeof(int)) throw new Exception("unexpected Invoke");
                Calls++;
                return Task.FromResult((TResult)(object)expected);
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
