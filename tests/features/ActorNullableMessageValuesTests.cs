using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorNullableMessageValuesTests
{
    [Fact]
    public async Task NullablePrimitiveMessageValuesPreserveScopedDispatchAndRejectEffects()
    {
        const string source = """
            module Demo
            type Input { selected: bool }
            type Message { number: int?
                name: string?
                active: bool? }
            actor Worker { Handle(message: Message): int { 1000 } }
            actor Conditional {
                Handle(message: Input): int {
                    await Invoke<Worker>(Message { number = if message.selected { 0 } else { null }
                        name = if message.selected { "" } else { null }
                        active = if message.selected { false } else { null } })
                }
            }
            actor Clear {
                Handle(message: Input): int {
                    await Invoke<Worker>(Message { number = null
                        name = null
                        active = null })
                }
            }
            actor Set {
                Handle(message: Input): int {
                    await Invoke<Worker>(Message { number = 0
                        name = ""
                        active = false })
                }
            }
            """;
        var compiled = DSharpCompiler.Compile(source, "nullable-message-values.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected pure nullable message values: {string.Join("; ", compiled.Diagnostics)}");
        var conditional = Assert.Single(compiled.Actors, actor => actor.Name == "Conditional");
        var clear = Assert.Single(compiled.Actors, actor => actor.Name == "Clear");
        var set = Assert.Single(compiled.Actors, actor => actor.Name == "Set");
        var target = Assert.Single(compiled.Actors, actor => actor.Name == "Worker");
        Assert.True(conditional.RequiresDispatcher && clear.RequiresDispatcher && set.RequiresDispatcher);
        Assert.False(target.RequiresDispatcher);
        var root = RepositoryRoot();
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime ABI missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-actor-null-values-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), HostProgram
                .Replace("CONDITIONAL_METHOD", conditional.ImplementationName, StringComparison.Ordinal)
                .Replace("CLEAR_METHOD", clear.ImplementationName, StringComparison.Ordinal)
                .Replace("SET_METHOD", set.ImplementationName, StringComparison.Ordinal)
                .Replace("TARGET_METHOD", target.ImplementationName, StringComparison.Ordinal));
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup><ItemGroup><Reference Include=\"DSharp.Runtime\"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Nullable message host build failed: {build.Output}");
            var host = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/Generated.dll"));
            Assert.True(host.ExitCode == 0 && host.Output.Contains("nullable messages passed"), $"Nullable message host failed: {host.Output}");
            CheckRejections();
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void CheckRejections()
    {
        const string common = """
            module Demo
            type Input { selected: bool }
            type Message { number: int?
                name: string?
                active: bool? }
            actor Worker { Handle(message: Message): int { 1 } }
            fn numberEffect(): int { 1 }
            fn textEffect(): string { "x" }
            fn boolEffect(): bool { true }
            """;
        string[] records = ["Message { number = numberEffect()\n name = null\n active = null }", "Message { number = null\n name = textEffect()\n active = null }", "Message { number = null\n name = null\n active = boolEffect() }"];
        foreach (var record in records)
        {
            var source = common + "\nactor Caller { Handle(message: Input): int { await Invoke<Worker>(" + record + ") } }";
            var result = DSharpCompiler.Compile(source, "unsafe-nullable-message.ds");
            Assert.True(result.CSharp is null && result.Diagnostics.Any(d => d.Code == "DS2047" && d.Path == "unsafe-nullable-message.ds"),
                $"Expected lifted-effect rejection for {record}: {string.Join("; ", result.Diagnostics)}");
        }
        const string longSource = "module Demo\ntype Message { value: long? }\nactor Worker { Handle(message: Message): int { 1 } }\nactor Caller { Handle(message: Unit): int { await Invoke<Worker>(Message { value = null }) } }";
        var longResult = DSharpCompiler.Compile(longSource, "unsupported-nullable-long.ds");
        Assert.True(longResult.CSharp is null && longResult.Diagnostics.Any(d => d.Code == "DS2047" && d.Path == "unsupported-nullable-long.ds"),
            $"Expected nullable long null rejection: {string.Join("; ", longResult.Diagnostics)}");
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
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Nullable actor message test timed out."); }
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
                MethodInfo Find(string name) => methods.Single(m => m.Name == name);
                var conditional = Find("CONDITIONAL_METHOD");
                var clear = Find("CLEAR_METHOD");
                var set = Find("SET_METHOD");
                var target = Find("TARGET_METHOD");
                Require(new[] { conditional, clear, set, target }.All(m => !m.IsPublic), "actor bodies remain internal");
                var targetInput = target.GetParameters().Single().ParameterType;
                var hosts = new[] { new Fake(), new Fake(), new Fake(), new Fake() };
                var callers = new[] { conditional, conditional, clear, set };
                var selected = new[] { true, false, true, false };
                var hasValues = new[] { true, false, false, true };
                var pending = new Task<int>[hosts.Length];
                for (var i = 0; i < hosts.Length; i++)
                {
                    var args = callers[i].GetParameters();
                    Require(args.Length == 2 && args[0].ParameterType == typeof(IActorDispatcher), "scoped dispatcher required");
                    var input = Activator.CreateInstance(args[1].ParameterType, new object?[] { selected[i] })!;
                    pending[i] = (Task<int>)callers[i].Invoke(null, new[] { (object)hosts[i], input })!;
                    Require(hosts[i].Calls.Count == 1 && !pending[i].IsCompleted, "one pending call per host");
                    var call = hosts[i].Calls[0];
                    Require((string)call.Route.GetType().GetProperty("Key")!.GetValue(call.Route)! == "Demo.Worker", "target route");
                    Require(call.Message!.GetType() == targetInput, "target message type");
                    Require(Equals(targetInput.GetProperty("number")!.GetValue(call.Message), hasValues[i] ? 0 : null), "nullable int");
                    Require(Equals(targetInput.GetProperty("name")!.GetValue(call.Message), hasValues[i] ? "" : null), "nullable text");
                    Require(Equals(targetInput.GetProperty("active")!.GetValue(call.Message), hasValues[i] ? false : null), "nullable bool");
                }
                hosts[2].Calls[0].Completion.SetResult(17);
                Require(await pending[2].WaitAsync(TimeSpan.FromSeconds(10)) == 17, "first completed result");
                Require(!pending[0].IsCompleted && !pending[1].IsCompleted && !pending[3].IsCompleted, "other hosts remain pending");
                foreach (var i in new[] { 3, 1, 0 })
                {
                    hosts[i].Calls[0].Completion.SetResult(i + 40);
                    Require(await pending[i].WaitAsync(TimeSpan.FromSeconds(10)) == i + 40, "independent result");
                }
                Console.WriteLine("nullable messages passed");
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
