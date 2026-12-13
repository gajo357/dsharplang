using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class OwnedScopeBeforeActorHelperTests
{
    private const string Common = """
        module Demo
        type Request { firstOpen: int
            firstInput: int
            firstCleanup: int
            secondOpen: int
            secondInput: int
            secondCleanup: int }
        type Output { value: int }
        async fn later(value: int): int { value }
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

    private const string Prefix = """
        using first = openFirst(message.firstOpen, message.firstCleanup) {
            await first.write(message.firstInput)
        }
        """;

    private static string Source(string prefix = Prefix, string relay = "await send(2, message)") => Common + $$"""

        actor Caller {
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
    public async Task HandleReleasesItsScopeBeforeTheHelperAcquiresItsOwnScope()
    {
        const string path = "owned-scope-before-actor-helper.ds";
        var compiled = DSharpCompiler.Compile(Source(), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        Assert.Empty(caller.Dependencies);
        Assert.True(caller.RequiresDispatcher);

        const string copy = "Request { firstOpen = message.firstOpen\n firstInput = message.firstInput\n firstCleanup = message.firstCleanup\n secondOpen = message.secondOpen\n secondInput = message.secondInput\n secondCleanup = message.secondCleanup }";
        var secondPrefix = Prefix.Replace("first =", "other =", StringComparison.Ordinal)
            .Replace("first.write", "other.write", StringComparison.Ordinal);
        (string Source, string Code)[] invalid =
        [
            (Source(Prefix.Replace("message.firstOpen,", "identity(message.firstOpen),", StringComparison.Ordinal)), "DS2047"),
            (Source(Prefix.Replace("await first.write(message.firstInput)", "()", StringComparison.Ordinal)), "DS2047"),
            (Source(Prefix.Replace("await first.write(message.firstInput)", "unrelated()", StringComparison.Ordinal)), "DS2047"),
            (Source(Prefix.Replace("await first.write(message.firstInput)", "first.write(message.firstInput)", StringComparison.Ordinal)), "DS2041"),
            (Source(relay: "await send(2, " + copy + ")"), "DS2047"),
            (Source(relay: "await send(identity(2), message)"), "DS2047"),
            (Source("using first = Connection(1, 0) { await send(2, message) }", relay: ""), "DS2047"),
            (Source(Prefix + "\n" + secondPrefix), "DS2047")
        ];
        foreach (var (source, code) in invalid)
        {
            Assert.NotEqual(Source(), source);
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

        var directory = Directory.CreateTempSubdirectory("dsharp-owned-scope-before-helper-");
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
            Assert.Contains("Handle scope released before helper", output);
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
            throw new TimeoutException("Generated Handle scope relay host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated Handle scope relay host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
            private sealed record Input(int FirstOpen = 1, int FirstInput = 3, int FirstCleanup = 0,
                int SecondOpen = 1, int SecondInput = 2, int SecondCleanup = 0);

            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static Task<int> Start(Dispatcher dispatcher, Input input)
            {
                var actorType = typeof(Program).Assembly.GetTypes().Single(type => type.Name == "__DSharp_Actor_1");
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var message = Activator.CreateInstance(handle.GetParameters()[0].ParameterType, input.FirstOpen,
                    input.FirstInput, input.FirstCleanup, input.SecondOpen, input.SecondInput, input.SecondCleanup)!;
                return (Task<int>)handle.Invoke(actor, [message])!;
            }

            static async Task Main()
            {
                await Check(new(), 21);
                await Check(new(SecondInput: 3), 14);

                await Reject<DivideByZeroException>(new(FirstOpen: 0, FirstCleanup: 1));
                await Reject<DivideByZeroException>(new(FirstInput: 0, SecondCleanup: 1));
                await Reject<OverflowException>(new(FirstInput: 0, FirstCleanup: 1, SecondOpen: 0));
                await Reject<OverflowException>(new(FirstCleanup: 1, SecondOpen: 0));
                await Reject<DivideByZeroException>(new(SecondOpen: 0, SecondCleanup: 1));
                await Reject<DivideByZeroException>(new(SecondInput: 0));
                await Reject<OverflowException>(new(SecondInput: 0, SecondCleanup: 1));
                Console.WriteLine("Handle scope released before helper");
            }

            static async Task Check(Input input, int value)
            {
                var dispatcher = new Dispatcher(value);
                var result = await Start(dispatcher, input).WaitAsync(Timeout);
                Require(result == 42 && dispatcher.Calls == 1, "a completed Handle scope must reach one helper Invoke");
            }

            static async Task Reject<T>(Input input) where T : Exception
            {
                var dispatcher = new Dispatcher(expected: -1);
                try
                {
                    await Start(dispatcher, input).WaitAsync(Timeout);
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
                    throw new Exception("Invoke must receive the helper scope's immutable result");
                return Task.FromResult((TResult)(object)42);
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
