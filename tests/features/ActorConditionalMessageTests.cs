using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorConditionalMessageTests
{
    [Fact]
    public async Task PureConditionalsSelectMessagesAndRejectEffects()
    {
        const string source = """
            module Demo
            type Input { enabled: bool
                alternate: bool }
            type Message { accepted: bool
                fallback: bool }
            actor Worker { Handle(message: Message): int { 1000 } }
            actor Caller {
                Handle(message: Input): int {
                    let selected = if message.enabled { message.alternate } else { true }
                    await Invoke<Worker>(Message { accepted = selected
                        fallback = if message.enabled { false } else { true } })
                }
            }
            """;
        var compiled = DSharpCompiler.Compile(source, "conditional-message.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected pure conditional message: {string.Join("; ", compiled.Diagnostics)}");
        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        var target = Assert.Single(compiled.Actors, actor => actor.Name == "Worker");
        Assert.True(caller.RequiresDispatcher);
        Assert.False(target.RequiresDispatcher);
        var root = RepositoryRoot();
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime ABI missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-actor-conditional-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), HostProgram.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal).Replace("TARGET_METHOD", target.ImplementationName, StringComparison.Ordinal));
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup><ItemGroup><Reference Include=\"DSharp.Runtime\"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Conditional message host build failed: {build.Output}");
            var host = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/Generated.dll"));
            Assert.True(host.ExitCode == 0 && host.Output.Contains("conditional messages passed"), $"Conditional message host failed: {host.Output}");
            CheckRejections();
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void CheckRejections()
    {
        const string common = """
            module Demo
            type Input { enabled: bool }
            type Message { accepted: bool }
            actor Worker { Handle(message: Message): int { 1 } }
            fn effect(): bool { true }
            """;
        string[] expressions = ["if effect() { true } else { false }", "if message.enabled { effect() } else { false }", "if message.enabled { true } else { effect() }", "if true { true } else { effect() }", "if message.enabled { let x = true\n x } else { false }"];
        foreach (var expression in expressions)
        {
            var source = common + "\nactor Caller { Handle(message: Input): int { let value = " + expression + "\n await Invoke<Worker>(Message { accepted = value }) } }";
            var result = DSharpCompiler.Compile(source, "unsafe-conditional.ds");
            Assert.True(result.CSharp is null && result.Diagnostics.Any(d => d.Code == "DS2047" && d.Path == "unsafe-conditional.ds"),
                $"Expected pure-data rejection for {expression}: {string.Join("; ", result.Diagnostics)}");
        }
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
        start.Environment.Remove("DSHARP_RUNTIME_ASSEMBLY");
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Actor conditional test timed out."); }
        return (process.ExitCode, await stdout + await stderr);
    }

    private const string HostProgram = """
        using System.Reflection;
        using DSharp.Runtime;
        static class Program
        {
            private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
            private static async Task Main()
            {
                var methods = typeof(Program).Assembly.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)).ToArray();
                var caller = methods.Single(m => m.Name == "CALLER_METHOD");
                var target = methods.Single(m => m.Name == "TARGET_METHOD");
                Require(!caller.IsPublic && !target.IsPublic, "actor bodies remain internal");
                var args = caller.GetParameters();
                Require(args.Length == 2 && args[0].ParameterType == typeof(IActorDispatcher), "scoped dispatcher required");
                var firstHost = new Fake();
                var secondHost = new Fake();
                var first = (Task<int>)caller.Invoke(null, new[] { (object)firstHost, Activator.CreateInstance(args[1].ParameterType, true, false)! })!;
                var second = (Task<int>)caller.Invoke(null, new[] { (object)secondHost, Activator.CreateInstance(args[1].ParameterType, false, true)! })!;
                Require(firstHost.Calls.Count == 1 && secondHost.Calls.Count == 1, "each dispatcher invoked once");
                var targetInput = target.GetParameters().Single().ParameterType;
                foreach (var (call, expected) in new[] { (firstHost.Calls[0], false), (secondHost.Calls[0], true) })
                {
                    Require((string)call.Route.GetType().GetProperty("Key")!.GetValue(call.Route)! == "Demo.Worker", "target route");
                    Require(call.Message!.GetType() == targetInput, "target message type");
                    Require((bool)targetInput.GetProperty("accepted")!.GetValue(call.Message)! == expected, "selected conditional value");
                    Require((bool)targetInput.GetProperty("fallback")!.GetValue(call.Message)! == expected, "conditional field value");
                }
                Require(!first.IsCompleted && !second.IsCompleted, "independent pending calls");
                secondHost.Calls[0].Completion.SetResult(17);
                Require(await second.WaitAsync(TimeSpan.FromSeconds(10)) == 17 && !first.IsCompleted, "second result is independent");
                firstHost.Calls[0].Completion.SetResult(42);
                Require(await first.WaitAsync(TimeSpan.FromSeconds(10)) == 42, "first result preserved");
                Console.WriteLine("conditional messages passed");
            }
        }
        sealed class Fake : IActorDispatcher
        {
            public readonly List<Call> Calls = new();
            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                if (typeof(TResult) != typeof(int)) throw new Exception("unexpected result");
                var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
                Calls.Add(new Call(route, message, completion));
                return (Task<TResult>)(object)completion.Task;
            }
            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        sealed record Call(object Route, object? Message, TaskCompletionSource<int> Completion);
        """;
}
