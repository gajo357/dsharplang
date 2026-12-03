using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorNullableValueFallbackTests
{
    [Fact]
    public async Task PureTextAndBooleanFallbackPreservesScopedDispatchAndRejectsEffects()
    {
        const string source = """
            module Demo
            type Input { name: string?
                enabled: bool?
                defaultName: string
                defaultEnabled: bool }
            type Message { name: string
                enabled: bool }
            actor Worker { Handle(message: Message): int { 1000 } }
            actor Caller {
                Handle(message: Input): int {
                    let name = message.name ?? message.defaultName
                    let enabled = message.enabled ?? message.defaultEnabled
                    await Invoke<Worker>(Message { name = name
                        enabled = enabled })
                }
            }
            """;
        var compiled = DSharpCompiler.Compile(source, "nullable-value-fallback.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected pure text and bool fallback: {string.Join("; ", compiled.Diagnostics)}");
        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        var target = Assert.Single(compiled.Actors, actor => actor.Name == "Worker");
        Assert.True(caller.RequiresDispatcher);
        Assert.False(target.RequiresDispatcher);
        var root = RepositoryRoot();
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime ABI missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-actor-value-fallback-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), HostProgram.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal).Replace("TARGET_METHOD", target.ImplementationName, StringComparison.Ordinal));
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup><ItemGroup><Reference Include=\"DSharp.Runtime\"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Value fallback host build failed: {build.Output}");
            var host = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/Generated.dll"));
            Assert.True(host.ExitCode == 0 && host.Output.Contains("value fallbacks passed"), $"Value fallback host failed: {host.Output}");
            CheckRejections();
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void CheckRejections()
    {
        const string common = """
            module Demo
            type Input { name: string?
                enabled: bool?
                wide: long? }
            type Message { value: int }
            actor Worker { Handle(message: Message): int { 1 } }
            fn textEffect(): string { "fallback" }
            fn boolEffect(): bool { true }
            fn read(): string? { null }
            """;
        string[] expressions = ["message.name ?? textEffect()", "message.enabled ?? boolEffect()", "read() ?? \"fallback\"", "message.wide ?? 1L"];
        foreach (var expression in expressions)
        {
            var source = common + "\nactor Caller { Handle(message: Input): int { let value = " + expression + "\n await Invoke<Worker>(Message { value = 1 }) } }";
            var result = DSharpCompiler.Compile(source, "unsafe-value-fallback.ds");
            Assert.True(result.CSharp is null && result.Diagnostics.Any(d => d.Code == "DS2047" && d.Path == "unsafe-value-fallback.ds"),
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
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Actor value fallback test timed out."); }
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
                var targetInput = target.GetParameters().Single().ParameterType;
                var hosts = new[] { new Fake(), new Fake(), new Fake(), new Fake() };
                var inputs = new object?[][] { new object?[] { "Ada", true, "fallback", false }, new object?[] { "", false, "fallback", true }, new object?[] { null, null, "fallback", true }, new object?[] { null, true, "other", false } };
                var expectedNames = new[] { "Ada", "", "fallback", "other" };
                var expectedEnabled = new[] { true, false, true, true };
                var pending = new Task<int>[hosts.Length];
                for (var i = 0; i < hosts.Length; i++)
                {
                    var input = Activator.CreateInstance(args[1].ParameterType, inputs[i])!;
                    pending[i] = (Task<int>)caller.Invoke(null, new[] { (object)hosts[i], input })!;
                    Require(hosts[i].Calls.Count == 1 && !pending[i].IsCompleted, "each host has one pending call");
                    var call = hosts[i].Calls[0];
                    Require((string)call.Route.GetType().GetProperty("Key")!.GetValue(call.Route)! == "Demo.Worker", "target route");
                    Require(call.Message!.GetType() == targetInput, "target message type");
                    Require((string)targetInput.GetProperty("name")!.GetValue(call.Message)! == expectedNames[i], "selected name");
                    Require((bool)targetInput.GetProperty("enabled")!.GetValue(call.Message)! == expectedEnabled[i], "selected flag");
                }
                hosts[2].Calls[0].Completion.SetResult(17);
                Require(await pending[2].WaitAsync(TimeSpan.FromSeconds(10)) == 17, "nullable result");
                Require(!pending[0].IsCompleted && !pending[1].IsCompleted && !pending[3].IsCompleted, "other hosts remain pending");
                foreach (var i in new[] { 3, 1, 0 })
                {
                    hosts[i].Calls[0].Completion.SetResult(i + 40);
                    Require(await pending[i].WaitAsync(TimeSpan.FromSeconds(10)) == i + 40, "independent result");
                }
                Console.WriteLine("value fallbacks passed");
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
