using System.Diagnostics;
using System.Security;
using System.Text.RegularExpressions;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class OwnedGeneratedResourcesTests
{
    private const string Source = """
        module Demo
        type Request { value: int }
        interface Tracker {
            mark(value: int): int
            async ready(): int
            async released(): int
        }
        resource Transaction(tracker: Tracker) {
            async read(): int { await tracker.ready() }
            async release(): Unit {
                let ignored = await tracker.released()
                let seen = tracker.mark(3)
                ()
            }
        }
        actor Worker(transaction: Transaction) {
            Handle(message: Request): int {
                let value = await transaction.read()
                message.value + value
            }
        }
        """;

    [Fact]
    public async Task GeneratedResourcesUseOwnedAttemptScopes()
    {
        var compiled = DSharpCompiler.Compile(Source, "claimed-generated.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0,
            $"Expected generated actor body: {string.Join("; ", compiled.Diagnostics)}");
        var actor = Assert.Single(compiled.Actors, item => item.Name == "Worker");
        Assert.Single(actor.Dependencies);
        var tracker = Regex.Match(compiled.CSharp!, @"public interface (?<name>[A-Za-z_][A-Za-z0-9_]*)\s*\{[^}]*__dsharp_method_ready\(", RegexOptions.Singleline);
        Assert.True(tracker.Success, "Generated tracker interface not found.");
        var root = RepositoryRoot();
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-claimed-body-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            var host = HostProgram.Replace("TRACKER_INTERFACE", tracker.Groups["name"].Value, StringComparison.Ordinal);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), host);
            var escaped = SecurityElement.Escape(runtime);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><AssemblyName>DSR</AssemblyName><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup><ItemGroup><Reference Include=\"DSharp.Runtime\"><HintPath>{escaped}</HintPath></Reference></ItemGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Generated host build failed: {build.Output}");
            var execution = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/DSR.dll"));
            Assert.True(execution.ExitCode == 0, $"Generated host failed: {execution.Output}");
            Assert.Contains("owned generated resources passed", execution.Output);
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
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Generated host timed out."); }
        return (process.ExitCode, await stdout + await stderr);
    }

    private const string HostProgram = """
        using System.Reflection;
        using DSharp.Generated;
        using DSharp.Runtime;

        static class Program
        {
            static void Require(bool value, string message) { if (!value) throw new Exception(message); }
            static async Task Main()
            {
                var types = typeof(Program).Assembly.GetTypes();
                var workerType = types.Single(t => t.Name == "__DSharp_Actor_0");
                Require(workerType.IsNestedAssembly, "actor type must remain internal");
                var method = workerType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Require(!method.IsPublic, "generated Handle must remain internal");
                var parameters = method.GetParameters();
                Require(parameters.Length == 1, "expected generated message");
                var resourceContract = workerType.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single().GetParameters().Single().ParameterType;
                var resourceType = types.Single(t => t.IsClass && !t.IsAbstract && resourceContract.IsAssignableFrom(t));
                var release = resourceType.GetMethod("__dsharp_method_release")!;
                var firstTracker = new Tracker(); var secondTracker = new Tracker();
                var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
                store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
                ClaimedAttempt Claim(string key, byte value)
                {
                    var id = Guid.NewGuid();
                    var request = new TargetedRequest("app", key, TargetedOperation.Dispatch, "target", [value], [1], []);
                    Require(store.Accept(request, id, "worker-v1").Kind == TargetedAcceptKind.Created, "accept");
                    return new ClaimedAttempt(store.Claim("app", key, id, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromSeconds(30)));
                }
                var calls = 0;
                var messages = new List<byte>();
                var instances = new List<object>();
                var resources = new List<object>();
                var releases = 0;
                object Construct(Type type, params object[] arguments) => Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null, arguments, null)!;
                ValueTask Release(object resource) { Interlocked.Increment(ref releases); return new ValueTask((Task)release.Invoke(resource, null)!); }
                Task<int> Start(ClaimedAttempt claim, Tracker tracker, bool failSetup = false)
                {
                    object? resource = null;
                    return claim.Run<AttemptResourceScope, object, object, int>("worker-v1",
                        record => { var value = record.Request.Payload[0]; messages.Add(value); return Activator.CreateInstance(parameters[0].ParameterType, (int)value)!; },
                        token => AttemptResourceScope.CreateAsync(async (scope, ct) =>
                        {
                            resource = await scope.AcquireAsync(_ => ValueTask.FromResult(Activator.CreateInstance(resourceType, tracker)!), Release, ct);
                            resources.Add(resource);
                            if (failSetup)
                                await scope.AcquireAsync<object>(_ => ValueTask.FromException<object>(SetupFault), Release, ct);
                        }, token),
                        _ => { var instance = Construct(workerType, resource!); instances.Add(instance); return instance; },
                        (actor, message, _) => { Interlocked.Increment(ref calls); return (Task<int>)method.Invoke(actor, [message])!; });
                }
                var first = Start(Claim("one", 7), firstTracker);
                var second = Start(Claim("two", 9), secondTracker);
                await firstTracker.ReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                await secondTracker.ReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Require(!first.IsCompleted && !second.IsCompleted && calls == 2 && messages.SequenceEqual(new byte[] { 7, 9 }) &&
                    instances.Count == 2 && !ReferenceEquals(instances[0], instances[1]) && resources.Count == 2 && !ReferenceEquals(resources[0], resources[1]),
                    "handles, messages, resources and actor instances must be independent");
                firstTracker.Ready.SetResult(10);
                await firstTracker.ReleaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Require(!first.IsCompleted && !second.IsCompleted, "cleanup must be awaited without completing another attempt");
                firstTracker.Released.SetResult(0);
                Require(await first.WaitAsync(TimeSpan.FromSeconds(10)) == 17, "first message and result");
                Require(releases == 1 && firstTracker.Marks == 1, "first cleanup exactly once");
                var fault = new InvalidOperationException("controlled dependency failure");
                secondTracker.Ready.SetException(fault);
                await secondTracker.ReleaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Require(!second.IsCompleted, "fault must await cleanup");
                secondTracker.Released.SetResult(0);
                try { await second.WaitAsync(TimeSpan.FromSeconds(10)); throw new Exception("expected fault"); }
                catch (InvalidOperationException observed) { Require(ReferenceEquals(observed, fault), "fault identity"); }
                Require(releases == 2 && secondTracker.Marks == 1 && calls == 2, "second cleanup and one call");
                var partialTracker = new Tracker();
                var partial = Start(Claim("partial", 3), partialTracker, failSetup: true);
                await partialTracker.ReleaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Require(!partial.IsCompleted && calls == 2 && instances.Count == 2 && releases == 3, "partial setup must await release before failure, without constructing an actor");
                partialTracker.Released.SetResult(0);
                try { await partial.WaitAsync(TimeSpan.FromSeconds(10)); throw new Exception("expected setup fault"); }
                catch (InvalidOperationException observed) { Require(ReferenceEquals(observed, SetupFault), "setup fault identity"); }
                Require(partialTracker.Marks == 1 && calls == 2 && instances.Count == 2 && releases == 3, "partial cleanup exactly once");
                Console.WriteLine("owned generated resources passed");
            }
            static readonly InvalidOperationException SetupFault = new("controlled setup failure");
        }
        sealed class Tracker : TRACKER_INTERFACE
        {
            public readonly TaskCompletionSource<int> Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource<int> Released = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource<bool> ReadStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource<bool> ReleaseStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public int Marks;
            public int __dsharp_method_mark(int value) { Interlocked.Increment(ref Marks); return value; }
            public Task<int> __dsharp_method_ready() { ReadStarted.TrySetResult(true); return Ready.Task; }
            public Task<int> __dsharp_method_released() { ReleaseStarted.TrySetResult(true); return Released.Task; }
        }
        """;
}
