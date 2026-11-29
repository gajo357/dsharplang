using System.Diagnostics;
using System.Security;
using System.Text.RegularExpressions;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ClaimedGeneratedActorTests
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
    public async Task ClaimedGeneratedBodiesUseIndependentResources()
    {
        var compiled = DSharpCompiler.Compile(Source, "claimed-generated.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0,
            $"Expected generated actor body: {string.Join("; ", compiled.Diagnostics)}");
        var actor = Assert.Single(compiled.Actors);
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
            var host = HostProgram.Replace("TRACKER_INTERFACE", tracker.Groups["name"].Value, StringComparison.Ordinal)
                .Replace("ACTOR_METHOD", actor.ImplementationName, StringComparison.Ordinal);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), host);
            var escaped = SecurityElement.Escape(runtime);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><AssemblyName>DSR</AssemblyName><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup><ItemGroup><Reference Include=\"DSharp.Runtime\"><HintPath>{escaped}</HintPath></Reference></ItemGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Generated host build failed: {build.Output}");
            var execution = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/DSR.dll"));
            Assert.True(execution.ExitCode == 0, $"Generated host failed: {execution.Output}");
            Assert.Contains("claimed generated bodies passed", execution.Output);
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
                var method = types.SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    .Single(m => m.Name == "ACTOR_METHOD");
                Require(!method.IsPublic, "generated Handle must remain internal");
                var parameters = method.GetParameters();
                Require(parameters.Length == 2, "expected generated resource and message");
                var resourceType = types.Single(t => t.IsClass && !t.IsAbstract && parameters[0].ParameterType.IsAssignableFrom(t));
                var release = resourceType.GetMethod("__dsharp_method_release")!;
                var firstTracker = new Tracker(); var secondTracker = new Tracker();
                var firstScope = new Scope(Activator.CreateInstance(resourceType, firstTracker)!, release);
                var secondScope = new Scope(Activator.CreateInstance(resourceType, secondTracker)!, release);
                Require(!ReferenceEquals(firstScope.Resource, secondScope.Resource), "resources must be distinct");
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
                var holders = new List<Holder>();
                Task<int> Start(ClaimedAttempt claim, Scope scope) => claim.Run<Scope, Holder, object, int>("worker-v1",
                    record => { var value = record.Request.Payload[0]; messages.Add(value); return Activator.CreateInstance(parameters[1].ParameterType, (int)value)!; },
                    _ => ValueTask.FromResult(scope), s => { var holder = new Holder(s.Resource); holders.Add(holder); return holder; },
                    (actor, message, _) => { Interlocked.Increment(ref calls); return (Task<int>)method.Invoke(null, [actor.Resource, message])!; });
                var first = Start(Claim("one", 7), firstScope);
                var second = Start(Claim("two", 9), secondScope);
                await firstTracker.ReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                await secondTracker.ReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Require(!first.IsCompleted && !second.IsCompleted && calls == 2 && messages.SequenceEqual(new byte[] { 7, 9 }) &&
                    holders.Count == 2 && !ReferenceEquals(holders[0], holders[1]), "handles, messages and holders must be independent");
                firstTracker.Ready.SetResult(10);
                await firstTracker.ReleaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Require(!first.IsCompleted && !second.IsCompleted, "cleanup must be awaited without completing another attempt");
                firstTracker.Released.SetResult(0);
                Require(await first.WaitAsync(TimeSpan.FromSeconds(10)) == 17, "first message and result");
                Require(firstScope.Disposals == 1 && firstTracker.Marks == 1, "first cleanup exactly once");
                var fault = new InvalidOperationException("controlled dependency failure");
                secondTracker.Ready.SetException(fault);
                await secondTracker.ReleaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Require(!second.IsCompleted, "fault must await cleanup");
                secondTracker.Released.SetResult(0);
                try { await second.WaitAsync(TimeSpan.FromSeconds(10)); throw new Exception("expected fault"); }
                catch (InvalidOperationException observed) { Require(ReferenceEquals(observed, fault), "fault identity"); }
                Require(secondScope.Disposals == 1 && secondTracker.Marks == 1 && calls == 2, "second cleanup and one call");
                Console.WriteLine("claimed generated bodies passed");
            }
        }
        sealed record Holder(object Resource);
        sealed class Scope(object resource, MethodInfo release) : IAsyncDisposable
        {
            public object Resource { get; } = resource;
            public int Disposals { get; private set; }
            public async ValueTask DisposeAsync() { Disposals++; await (Task)release.Invoke(Resource, null)!; }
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
