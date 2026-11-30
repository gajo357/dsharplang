using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class FinishedResourceBeforeInvokeTests
{
    private const string Common = """
        module Demo
        type Request { value: int }
        async fn later(value: int): int { value }
        async fn fail(): int { 1 / 0 }
        fn identity(value: int): int { value }
        resource Reader(value: int) { read(): int { value } readWith(extra: int): int { value + extra } release(): Unit { () } }
        resource AsyncReader(value: int) {
            async read(): int { await later(value) }
            async release(): Unit { let ignored = await later(1)
                () }
        }
        resource Broken(value: int) {
            read(): int { value }
            release(): Unit { let ignored = 1 / 0
                () }
        }
        resource AsyncBroken(value: int) {
            read(): int { value }
            async release(): Unit { let ignored = await fail()
                () }
        }
        actor Worker { Handle(message: Request): int { message.value } }
        """;

    [Fact]
    public async Task FinishedOwnedReadsPrecedeActorInvocation()
    {
        var invalid = new[]
        {
            "actor Caller { Handle(message: Request): int { using item = Reader(7) { await Invoke<Worker>(message) } } }",
            "actor Caller { Handle(message: Request): int { let item = using resource = Reader(7) { resource }\n await Invoke<Worker>(message) } }",
            "actor Caller { Handle(message: Request): int { let value = identity(7)\n await Invoke<Worker>(Request { value = value }) } }",
            "actor Caller { Handle(message: Request): int { let value = using item = Reader(identity(7)) { item.read() }\n await Invoke<Worker>(Request { value = value }) } }",
            "actor Caller { Handle(message: Request): int { let value = using item = Reader(7) { item.readWith(identity(1)) }\n await Invoke<Worker>(Request { value = value }) } }",
            "actor Caller { Handle(message: Request): int { await Invoke<Worker>(Request { value = using item = Reader(7) { item.read() } }) } }",
            "actor Caller { Handle(message: Request): int { let value = using item = Reader(7) { identity(item.read()) }\n await Invoke<Worker>(Request { value = value }) } }"
        };
        foreach (var body in invalid)
        {
            var result = DSharpCompiler.Compile(Common + "\n" + body, "invalid-finished-resource.ds");
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(d => d.Code is "DS2047" or "DS2041"),
                $"Expected lifetime or bounded-actor rejection for {body}: {string.Join("; ", result.Diagnostics)}");
            Assert.All(result.Diagnostics, d => Assert.Equal("invalid-finished-resource.ds", d.Path));
        }

        const string actors = """
            actor Caller { Handle(message: Request): int {
                let value = using item = Reader(message.value) { item.read() }
                await Invoke<Worker>(Request { value = value })
            } }
            actor AsyncCaller { Handle(message: Request): int {
                let value = using item = AsyncReader(message.value) { await item.read() }
                await Invoke<Worker>(Request { value = value })
            } }
            actor BrokenCaller { Handle(message: Request): int {
                let value = using item = Broken(message.value) { item.read() }
                await Invoke<Worker>(Request { value = value })
            } }
            actor AsyncBrokenCaller { Handle(message: Request): int {
                let value = using item = AsyncBroken(message.value) { item.read() }
                await Invoke<Worker>(Request { value = value })
            } }
            """;
        var compiled = DSharpCompiler.Compile(Common + "\n" + actors, "finished-resource.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected completed resource scopes before actor Invoke: {string.Join("; ", compiled.Diagnostics)}");
        var root = RepositoryRoot();
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-finished-resource-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), Host);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup><ItemGroup><Reference Include=\"DSharp.Runtime\"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Generated host build failed: {build.Output}");
            var execution = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/Generated.dll"));
            Assert.True(execution.ExitCode == 0 && execution.Output.Contains("finished resource passed"), $"Generated host failed: {execution.Output}");
        }
        finally { Directory.Delete(directory, true); }
    }

    private static string RepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "DSharp.slnx"))) current = current.Parent;
        return current?.FullName ?? throw new InvalidOperationException("Repository root was not found.");
    }

    private static async Task<(int ExitCode, string Output)> Run(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Generated host timed out."); }
        return (process.ExitCode, await stdout + await stderr);
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;
        static class Program
        {
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
            static Task<int> Start(int index, Fake dispatcher, int value)
            {
                var type = typeof(Program).Assembly.GetTypes().Single(t => t.Name == "__DSharp_Actor_" + index);
                var handle = type.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var instance = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var message = Activator.CreateInstance(handle.GetParameters().Single().ParameterType, value)!;
                return (Task<int>)handle.Invoke(instance, [message])!;
            }
            static async Task Main()
            {
                foreach (var (index, value) in new[] { (1, 7), (2, 9) })
                {
                    var dispatcher = new Fake(value);
                    var pending = Start(index, dispatcher, value);
                    Require(dispatcher.Calls == 1 && !pending.IsCompleted, "completed resource data must reach one pending Invoke");
                    dispatcher.Gate.SetResult(42);
                    Require(await pending.WaitAsync(TimeSpan.FromSeconds(10)) == 42, "declared result is preserved");
                }
                foreach (var index in new[] { 3, 4 })
                {
                    var blocked = new Fake(11);
                    try { await Start(index, blocked, 11).WaitAsync(TimeSpan.FromSeconds(10)); throw new Exception("expected release fault"); }
                    catch (DivideByZeroException) { }
                    Require(blocked.Calls == 0, "release failure must prevent actor admission");
                }
                Console.WriteLine("finished resource passed");
            }
        }
        sealed class Fake(int expected) : IActorDispatcher
        {
            public int Calls;
            public readonly TaskCompletionSource<int> Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if (route.Key != "Demo.Worker" || typeof(TResult) != typeof(int) ||
                    (int)message!.GetType().GetProperty("value")!.GetValue(message)! != expected) throw new Exception("wrong route or resource data");
                return (Task<TResult>)(object)Gate.Task;
            }
            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
