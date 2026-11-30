using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ClaimedContextDispatcherTests
{
    [Fact]
    public async Task GeneratedActorsUseTheirSelectedAttemptDispatchers()
    {
        const string source = """
            module Demo
            type Request { value: int }
            actor Target { Handle(message: Request): int { message.value } }
            actor Caller { Handle(message: Request): int { await Invoke<Target>(message) } }
            """;
        var compiled = DSharpCompiler.Compile(source, "claimed-context-dispatch.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0,
            $"Expected generated dispatcher actors: {string.Join("; ", compiled.Diagnostics)}");
        Assert.True(Assert.Single(compiled.Actors, actor => actor.Name == "Caller").RequiresDispatcher);
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "DSharp.slnx"))) current = current.Parent;
        var root = current?.FullName ?? throw new InvalidOperationException("Repository root was not found.");
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-context-host-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), Host);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><AssemblyName>DSR</AssemblyName><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup><ItemGroup><Reference Include=\"DSharp.Runtime\"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Context host build failed: {build.Output}");
            var execution = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/DSR.dll"));
            Assert.True(execution.ExitCode == 0 && execution.Output.Contains("claimed dispatch contexts passed"), $"Context host failed: {execution.Output}");
        }
        finally { Directory.Delete(directory, true); }
    }

    private static async Task<(int ExitCode, string Output)> Run(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Context host timed out."); }
        return (process.ExitCode, await stdout + await stderr);
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Generated;
        using DSharp.Runtime;
        static class Program
        {
            static void Require(bool value, string message) { if (!value) throw new Exception(message); }
            static TaskCompletionSource<T> Signal<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);
            static async Task Main()
            {
                var caller = typeof(Program).Assembly.GetTypes().Single(t => t.Name == "__DSharp_Actor_1");
                var handle = caller.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Require(caller.IsNestedAssembly && !handle.IsPublic, "generated actor stays internal");
                var messageType = handle.GetParameters().Single().ParameterType;
                var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
                store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
                (ClaimedAttempt Claim, Guid Invocation, Guid Attempt) Claim(string app, string parent, byte value)
                {
                    var id = Guid.NewGuid(); var attempt = Guid.NewGuid();
                    var request = new TargetedRequest(app, "one", TargetedOperation.Invoke, "Demo.Caller", [value], [1], [], parent, parent + "-attempt");
                    Require(store.Accept(request, id, "caller-v1").Kind == TargetedAcceptKind.Created, "accept");
                    return (new ClaimedAttempt(store.Claim(app, "one", id, attempt, Guid.NewGuid(), TimeSpan.FromSeconds(30))), id, attempt);
                }
                var a = Claim("app-a", "parent-a", 7); var b = Claim("app-b", "parent-b", 9);
                var gateA = Signal<int>(); var gateB = Signal<int>(); var releaseA = Signal<bool>(); var releaseB = Signal<bool>();
                var releasingA = Signal<bool>(); var releasingB = Signal<bool>();
                var identities = new List<AttemptInvocationContext>(); var dispatchers = new List<Fake>(); var instances = new List<object>();
                var messages = new Dictionary<Guid, object>(); var releases = 0;
                Task<AttemptObservation<int>> Start(ClaimedAttempt claim, TaskCompletionSource<int> gate, TaskCompletionSource<bool> releasing, TaskCompletionSource<bool> release) =>
                    claim.ObserveOwnedWithContext<object, object, int>("caller-v1",
                        record => { var message = Activator.CreateInstance(messageType, (int)record.Request.Payload[0])!; messages.Add(record.InvocationId, message); return message; },
                        async (context, scope, token) =>
                        {
                            identities.Add(context);
                            await scope.AcquireAsync(_ => ValueTask.FromResult(new object()),
                                async _ => { Interlocked.Increment(ref releases); releasing.SetResult(true); await release.Task; }, token);
                        },
                        (context, _) =>
                        {
                            Require(ReferenceEquals(context, identities[^1]), "same context supplied to factory");
                            var dispatcher = new Fake(context, messages[context.InvocationId], gate); dispatchers.Add(dispatcher);
                            var instance = Activator.CreateInstance(caller, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                            instances.Add(instance); return instance;
                        },
                        (actor, message, _) => (Task<int>)handle.Invoke(actor, [message])!);
                var first = Start(a.Claim, gateA, releasingA, releaseA); var second = Start(b.Claim, gateB, releasingB, releaseB);
                Require(dispatchers.Count == 2 && instances.Count == 2 && !ReferenceEquals(instances[0], instances[1]), "distinct actor instances");
                Require(dispatchers[0].Calls == 1 && dispatchers[1].Calls == 1 && !first.IsCompleted && !second.IsCompleted, "one independently suspended call each");
                Require((identities[0].ApplicationId, identities[0].InvocationId, identities[0].AttemptId, identities[0].SelectedImplementation, identities[0].ParentInvocationId) == ("app-a", a.Invocation, a.Attempt, "caller-v1", "parent-a"), "first context");
                Require((identities[1].ApplicationId, identities[1].InvocationId, identities[1].AttemptId, identities[1].SelectedImplementation, identities[1].ParentInvocationId) == ("app-b", b.Invocation, b.Attempt, "caller-v1", "parent-b"), "second context");
                gateA.SetResult(17); await releasingA.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Require(!first.IsCompleted && !second.IsCompleted && releases == 1, "first cleanup awaited independently");
                releaseA.SetResult(true); var result = await first.WaitAsync(TimeSpan.FromSeconds(10));
                Require(result.HasResult && result.Result == 17 && result.HandleException is null, "first declared result");
                var fault = new InvalidOperationException("controlled child failure"); gateB.SetException(fault);
                await releasingB.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Require(!second.IsCompleted && releases == 2, "fault awaits second cleanup");
                releaseB.SetResult(true); var failed = await second.WaitAsync(TimeSpan.FromSeconds(10));
                Require(!failed.HasResult && ReferenceEquals(failed.HandleException, fault) && failed.CleanupException is null, "second fault preserved");
                Console.WriteLine("claimed dispatch contexts passed");
            }
        }
        sealed class Fake(AttemptInvocationContext context, object expectedMessage, TaskCompletionSource<int> result) : IActorDispatcher
        {
            public int Calls;
            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if (route.Key != "Demo.Target" || !ReferenceEquals(message, expectedMessage) || typeof(TResult) != typeof(int) || context.InvocationId == Guid.Empty)
                    throw new Exception("wrong route, message, context or result type");
                return (Task<TResult>)(object)result.Task;
            }
            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
