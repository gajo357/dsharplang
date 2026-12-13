using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorHelperOwnedScopeTests
{
    private const string Common = """
        module Demo
        type Request { openInput: int
            readInput: int
            cleanup: int }
        type Output { value: int }
        async fn later(value: int): int { value }
        fn identity(value: int): int { value }
        resource Reader(seed: int, cleanup: int) {
            async read(input: int): int { seed / await later(input) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        async fn openReader(divisor: int, factor: int, cleanup: int): Reader {
            Reader(84 / await later(divisor) / factor, cleanup)
        }
        actor Worker { Handle(message: Output): int { message.value } }
        """;

    private const string Local =
        "let value = using reader = await openReader(message.openInput, factor, message.cleanup) { await reader.read(message.readInput) }";

    private static string Source(string local = Local, string target = "Output { value = value }",
        string handle = "await send(2, message)", string common = Common) => common + $$"""

        actor Caller {
            async send(factor: int, message: Request): int {
                {{local}}
                await Invoke<Worker>({{target}})
            }
            Handle(message: Request): int { {{handle}} }
        }
        """;

    [Fact]
    public async Task DirectlyAwaitedActorHelperReleasesItsScopeBeforeForwardingAnImmutableValue()
    {
        const string path = "actor-helper-owned-scope.ds";
        var compiled = DSharpCompiler.Compile(Source(), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        Assert.Empty(caller.Dependencies);
        Assert.True(caller.RequiresDispatcher);

        const string copiedInput = "Request { openInput = message.openInput\n readInput = message.readInput\n cleanup = message.cleanup }";
        const string changedInput = "Request { openInput = message.openInput\n readInput = value\n cleanup = message.cleanup }";
        var sameTypeTarget = Common.Replace("Handle(message: Output): int { message.value }",
            "Handle(message: Request): int { message.readInput }", StringComparison.Ordinal);
        (string Source, string Code)[] rejectedSources =
        [
            (Source(local: "let value = identity(message.readInput)"), "DS2047"),
            (Source(local: Local.Replace("await reader.read(message.readInput)", "reader", StringComparison.Ordinal)), "DS2041"),
            (Source(local: Local.Replace("await reader.read(message.readInput)", "reader.read(message.readInput)", StringComparison.Ordinal)), "DS2041"),
            (Source(local: Local.Replace("await reader.read(message.readInput)", "await Invoke<Worker>(Output { value = message.readInput })", StringComparison.Ordinal)), "DS2047"),
            (Source(local: Local + "\nlet unrelated = message.readInput"), "DS2047"),
            (Source(handle: "await send(identity(2), message)"), "DS2047"),
            (Source(handle: "await send(2, " + copiedInput + ")"), "DS2047"),
            (Source(handle: "using outer = Reader(42, 0) { await send(2, message) }"), "DS2047"),
            (Source(target: changedInput, common: sameTypeTarget), "DS2047")
        ];
        foreach (var (source, code) in rejectedSources)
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

        var directory = Directory.CreateTempSubdirectory("dsharp-actor-helper-owned-scope-");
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
            Assert.Contains("actor helper owned scope passed", output);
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
            throw new TimeoutException("Generated actor helper owned-scope host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated actor helper owned-scope host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static Task<int> Start(Dispatcher dispatcher, int openInput, int readInput, int cleanup)
            {
                var actorType = typeof(Program).Assembly.GetTypes().Single(type => type.Name == "__DSharp_Actor_1");
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var message = Activator.CreateInstance(handle.GetParameters()[0].ParameterType, openInput, readInput, cleanup)!;
                return (Task<int>)handle.Invoke(actor, [message])!;
            }

            static async Task Main()
            {
                var first = new Dispatcher(21);
                var second = new Dispatcher(14);
                var firstCall = Start(first, 1, 2, 0);
                var secondCall = Start(second, 1, 3, 0);
                await Task.WhenAll(first.Entered.Task, second.Entered.Task).WaitAsync(Timeout);
                Require(first.Calls == 1 && second.Calls == 1 && !firstCall.IsCompleted && !secondCall.IsCompleted,
                    "each helper must await its own single Invoke");
                var fault = new InvalidOperationException("second dispatcher fault");
                second.Result.SetException(fault);
                try { await secondCall.WaitAsync(Timeout); throw new Exception("expected dispatcher fault"); }
                catch (InvalidOperationException observed) { Require(ReferenceEquals(fault, observed), "dispatcher fault identity changed"); }
                Require(!firstCall.IsCompleted, "another dispatcher completed the first helper");
                first.Result.SetResult(42);
                Require(await firstCall.WaitAsync(Timeout) == 42, "helper did not return its dispatcher result");

                await Reject<DivideByZeroException>(0, 2, 1);
                await Reject<DivideByZeroException>(1, 0, 0);
                await Reject<OverflowException>(1, 0, 1);
                await Reject<OverflowException>(1, 2, 1);
                Console.WriteLine("actor helper owned scope passed");
            }

            static async Task Reject<T>(int openInput, int readInput, int cleanup) where T : Exception
            {
                var dispatcher = new Dispatcher(expected: -1);
                try
                {
                    await Start(dispatcher, openInput, readInput, cleanup).WaitAsync(Timeout);
                    throw new Exception("expected an acquisition, read or release fault");
                }
                catch (T) { }
                Require(dispatcher.Calls == 0, "a scope fault must prevent helper Invoke");
            }
        }

        sealed class Dispatcher(int expected) : IActorDispatcher
        {
            public int Calls;
            public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<int> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if (route.Key != "Demo.Worker" || typeof(TResult) != typeof(int) ||
                    (int)message!.GetType().GetProperty("value")!.GetValue(message)! != expected)
                    throw new Exception("Invoke must receive only the helper scope's immutable result");
                Entered.SetResult();
                return (Task<TResult>)(object)Result.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
