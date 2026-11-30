using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorOwnedFactoryBeforeInvokeTests
{
    private const string Common = """
        module Demo
        type Request { value: int }
        fn identity(value: int): int { value }
        resource Reader(value: int) {
            read(): int { value }
            release(): Unit { let checked = 1 / value
                () }
        }
        fn open(value: int): Reader { Reader(value) }
        async fn openAsync(value: int): Reader { Reader(value) }
        fn fail(value: int): Reader { Reader(1 / value) }
        async fn failAsync(value: int): Reader { Reader(1 / value) }
        actor Worker { Handle(message: Request): int { message.value } }
        """;

    [Fact]
    public async Task OwnedFactoriesTransferBeforeActorInvoke()
    {
        string[] invalid =
        [
            "let value = using item = open(identity(7)) { item.read() }\n await Invoke<Worker>(Request { value = value })",
            "let item = open(7)\n await Invoke<Worker>(message)",
            "let value = using item = openAsync(7) { item.read() }\n await Invoke<Worker>(Request { value = value })",
            "using item = open(7) { await Invoke<Worker>(message) }",
            "let value = using item = open(7) { item }\n await Invoke<Worker>(message)"
        ];
        string[] expected = ["DS2047", "DS2041", "DS2041", "DS2047", "DS2041"];
        foreach (var (body, code) in invalid.Zip(expected))
        {
            var result = DSharpCompiler.Compile(Common + "\nactor Caller { Handle(message: Request): int { " + body + " } }", "invalid-actor-factory.ds");
            Assert.Null(result.CSharp);
            Assert.Contains(result.Diagnostics, d => d.Code == code);
            Assert.All(result.Diagnostics, d => Assert.Equal("invalid-actor-factory.ds", d.Path));
        }
        const string actors = """
            actor Caller { Handle(message: Request): int {
                let value = using item = open(message.value) { item.read() }
                await Invoke<Worker>(Request { value = value })
            } }
            actor AsyncCaller { Handle(message: Request): int {
                let value = using item = await openAsync(message.value) { item.read() }
                await Invoke<Worker>(Request { value = value })
            } }
            actor FaultCaller { Handle(message: Request): int {
                let value = using item = fail(message.value) { item.read() }
                await Invoke<Worker>(Request { value = value })
            } }
            actor AsyncFaultCaller { Handle(message: Request): int {
                let value = using item = await failAsync(message.value) { item.read() }
                await Invoke<Worker>(Request { value = value })
            } }
            """;
        var compiled = DSharpCompiler.Compile(Common + "\n" + actors, "actor-owned-factory.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected completed factory scopes: {string.Join("; ", compiled.Diagnostics)}");
        var root = RepositoryRoot();
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-actor-owned-factory-" + Guid.NewGuid().ToString("N"));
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
            Assert.True(execution.ExitCode == 0 && execution.Output.Contains("actor owned factory passed"), $"Generated host failed: {execution.Output}");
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
                foreach (var index in new[] { 1, 2 })
                {
                    var dispatcher = new Fake();
                    var pending = Start(index, dispatcher, 7);
                    Require(dispatcher.Calls == 1 && !pending.IsCompleted, "completed factory scope must reach one pending Invoke");
                    dispatcher.Gate.SetResult(42);
                    Require(await pending.WaitAsync(TimeSpan.FromSeconds(10)) == 42, "declared result is preserved");
                }
                foreach (var index in new[] { 1, 2, 3, 4 })
                {
                    var blocked = new Fake();
                    try { await Start(index, blocked, 0).WaitAsync(TimeSpan.FromSeconds(10)); throw new Exception("expected factory or cleanup fault"); }
                    catch (DivideByZeroException) { }
                    Require(blocked.Calls == 0, "factory or cleanup fault must prevent admission");
                }
                Console.WriteLine("actor owned factory passed");
            }
        }
        sealed class Fake : IActorDispatcher
        {
            public int Calls;
            public readonly TaskCompletionSource<int> Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if (route.Key != "Demo.Worker" || typeof(TResult) != typeof(int) ||
                    (int)message!.GetType().GetProperty("value")!.GetValue(message)! != 7) throw new Exception("wrong route or data");
                return (Task<TResult>)(object)Gate.Task;
            }
            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
