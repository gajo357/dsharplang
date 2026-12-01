using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class DispatcherCancellationTests
{
    [Fact]
    public async Task GeneratedDispatcherAwaitablesPreserveCancellationAndFaults()
    {
        SourceFile[] sources =
        [
            new("contracts.ds", "module Contracts\ntype Event { value: int }"),
            new("workers.ds", """
                module Workers
                import Contracts
                actor Worker { Handle(message: Event): int { message.value } }
                async fn invoke(message: Event): int { await Invoke<Worker>(message) }
                async fn target(message: Event) { await Dispatch<Worker>(message) }
                async fn publish(message: Event) { await Dispatch(message) }
                """),
            new("app.ds", """
                module App
                import Contracts
                import Workers
                async fn invokeRelay(message: Event): int { await Workers.invoke(message) }
                async fn targetRelay(message: Event) { await Workers.target(message) }
                async fn publishRelay(message: Event) { await Workers.publish(message) }
                """)
        ];
        var compiled = DSharpCompiler.Compile(sources);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected typed dispatcher entries: {string.Join("; ", compiled.Diagnostics)}");
        var root = RepositoryRoot();
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime ABI missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-dispatch-cancel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), HostProgram);
            var escaped = SecurityElement.Escape(runtime);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup><ItemGroup><Reference Include=\"DSharp.Runtime\"><HintPath>{escaped}</HintPath></Reference></ItemGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Dispatcher cancellation host build failed: {build.Output}");
            var host = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/Generated.dll"));
            Assert.True(host.ExitCode == 0, $"Dispatcher cancellation host failed: {host.Output}");
            Assert.Contains("dispatcher cancellation passed", host.Output);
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
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Dispatcher cancellation host timed out."); }
        return (process.ExitCode, await stdout + await stderr);
    }

    private const string HostProgram = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
            static async Task Main()
            {
                var assembly = typeof(Program).Assembly;
                var worker = assembly.GetTypes().Single(t => t.Name == "Workers");
                var app = assembly.GetTypes().Single(t => t.Name == "App");
                foreach (var entry in new[] { (worker, "invoke", 0), (worker, "target", 1), (worker, "publish", 2), (app, "invokeRelay", 0), (app, "targetRelay", 1), (app, "publishRelay", 2) })
                {
                    var method = entry.Item1.GetMethod(entry.Item2, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
                    var parameters = method.GetParameters();
                    Require(parameters.Length == 2 && parameters[0].ParameterType == typeof(IActorDispatcher), "dispatcher parameter");
                    var expectedType = entry.Item3 == 0 ? typeof(int) : entry.Item3 == 1 ? typeof(InvocationReceipt) : typeof(PublicationReceipt);
                    Require(method.ReturnType == typeof(Task<>).MakeGenericType(expectedType), "typed return");
                    var first = new Fake();
                    var second = new Fake();
                    var firstMessage = Activator.CreateInstance(parameters[1].ParameterType, 7)!;
                    var secondMessage = Activator.CreateInstance(parameters[1].ParameterType, 8)!;
                    Task Start(Fake fake, object message) => (Task)method.Invoke(null, new[] { (object)fake, message })!;
                    var cancelled = Start(first, firstMessage);
                    var other = Start(second, secondMessage);
                    Require(first.Kind == entry.Item3 && second.Kind == entry.Item3 && first.Calls == 1 && second.Calls == 1, "one matching operation per host");
                    Require(ReferenceEquals(first.Message, firstMessage) && ReferenceEquals(second.Message, secondMessage), "message evaluated once and forwarded");
                    Require(ReferenceEquals(first.Key, second.Key), "shared route or message identity");
                    Require(!cancelled.IsCompleted && !other.IsCompleted, "calls start pending");
                    using var source = new CancellationTokenSource();
                    source.Cancel();
                    first.Cancel(source.Token);
                    try { await cancelled.WaitAsync(TimeSpan.FromSeconds(10)); throw new Exception("expected cancellation"); }
                    catch (OperationCanceledException e) { Require(e.CancellationToken == source.Token, "cancellation provenance"); }
                    Require(cancelled.IsCanceled && !other.IsCompleted, "cancelled task and independent host");
                    var expected = second.Complete();
                    await other.WaitAsync(TimeSpan.FromSeconds(10));
                    var actual = other.GetType().GetProperty("Result")!.GetValue(other);
                    Require(entry.Item3 == 0 ? Equals(expected, actual) : ReferenceEquals(expected, actual), "exact successful result or receipt");
                    var failure = new InvalidOperationException("host failure");
                    var asyncFake = new Fake();
                    var failed = Start(asyncFake, firstMessage);
                    asyncFake.Fail(failure);
                    try { await failed.WaitAsync(TimeSpan.FromSeconds(10)); throw new Exception("expected fault"); }
                    catch (InvalidOperationException e) { Require(ReferenceEquals(e, failure), "asynchronous fault identity"); }
                    var syncFake = new Fake { SynchronousFault = failure };
                    try { await Start(syncFake, firstMessage).WaitAsync(TimeSpan.FromSeconds(10)); throw new Exception("expected synchronous fault"); }
                    catch (InvalidOperationException e) { Require(ReferenceEquals(e, failure), "synchronous fault identity"); }
                    Require(syncFake.Calls == 1, "synchronous failure dispatched once");
                }
                Console.WriteLine("dispatcher cancellation passed");
            }
        }
        sealed class Fake : IActorDispatcher
        {
            readonly TaskCompletionSource<int> invoke = new(TaskCreationOptions.RunContinuationsAsynchronously);
            readonly TaskCompletionSource<InvocationReceipt> target = new(TaskCreationOptions.RunContinuationsAsynchronously);
            readonly TaskCompletionSource<PublicationReceipt> publication = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public int Calls; public int Kind = -1; public object? Key; public object? Message; public Exception? SynchronousFault;
            void Record(int kind, object key, object? message) { Calls++; Kind = kind; Key = key; Message = message; if (SynchronousFault is not null) throw SynchronousFault; }
            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Record(0, route, message);
                if (typeof(TResult) != typeof(int)) throw new Exception("unexpected result");
                return (Task<TResult>)(object)invoke.Task;
            }
            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) { Record(1, route, message); return target.Task; }
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) { Record(2, contract, message); return publication.Task; }
            public void Cancel(CancellationToken token) { if (Kind == 0) invoke.SetCanceled(token); else if (Kind == 1) target.SetCanceled(token); else publication.SetCanceled(token); }
            public void Fail(Exception failure) { if (Kind == 0) invoke.SetException(failure); else if (Kind == 1) target.SetException(failure); else publication.SetException(failure); }
            public object Complete() { if (Kind == 0) { invoke.SetResult(42); return 42; } if (Kind == 1) { var r = new InvocationReceipt(); target.SetResult(r); return r; } var p = new PublicationReceipt(); publication.SetResult(p); return p; }
        }
        """;
}
