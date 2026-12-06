using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class AsyncResourceTypedOutcomeTests
{
    [Fact(DisplayName = "Async resource cleanup awaits typed propagation and early return")]
    public async Task AsyncCleanupPreservesTypedOutcomesAndSuppressesEffects()
    {
        const string source = """
            module Demo
            interface Steps {
                async ready(): int
                async released(): int
                mark(): int
            }
            resource Guard(steps: Steps) {
                async release(): Unit { let ignored = await steps.released()
                    () }
            }
            async fn choose(steps: Steps, fail: bool): Result<int, string> {
                let ignored = await steps.ready()
                if fail { Error("failure") } else { Success(41) }
            }
            async fn propagated(steps: Steps, fail: bool): Result<int, string> {
                using guard = Guard(steps)
                let value = (await choose(steps, fail))?
                let ignored = steps.mark()
                Success(value + 1)
            }
            async fn early(steps: Steps): Result<int, string> {
                using guard = Guard(steps)
                return Error("early")
            }
            fn classify(result: Result<int, string>): int {
                match result {
                    Success(value) => value
                    Error(error) => if error == "failure" { -1 } else { if error == "early" { -2 } else { -3 } }
                }
            }
            async fn propagatedCode(steps: Steps, fail: bool): int { classify(await propagated(steps, fail)) }
            async fn earlyCode(steps: Steps): int { classify(await early(steps)) }
            """;
        var compiled = DSharpCompiler.Compile(source, "async-resource-typed-outcomes.ds");
        Assert.True(compiled.CSharp is not null, string.Join("\n", compiled.Diagnostics));
        Assert.Empty(compiled.Diagnostics);
        await WithGenerated(compiled.CSharp!, async type =>
        {
            var propagated = Method(type, "propagatedCode");
            var early = Method(type, "earlyCode");
            StepsProxy NewSteps() => (StepsProxy)DispatchProxy.Create(propagated.GetParameters()[0].ParameterType, typeof(StepsProxy));
            Task<int> Run(StepsProxy steps, bool fail) => (Task<int>)propagated.Invoke(null, new object[] { steps, fail })!;
            Task<int> RunEarly(StepsProxy steps) => (Task<int>)early.Invoke(null, new object[] { steps })!;

            foreach (var fail in new[] { true, false })
            {
                var steps = NewSteps();
                var pending = Run(steps, fail);
                Assert.Equal(new[] { "ready" }, steps.Events);
                Assert.False(pending.IsCompleted);
                steps.Ready.SetResult(0);
                await steps.ReleaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Equal(fail ? new[] { "ready", "release" } : new[] { "ready", "mark", "release" }, steps.Events);
                Assert.False(pending.IsCompleted);
                steps.Released.SetResult(0);
                Assert.Equal(fail ? -1 : 42, await pending.WaitAsync(TimeSpan.FromSeconds(10)));
                Assert.Equal(fail ? new[] { "ready", "release" } : new[] { "ready", "mark", "release" }, steps.Events);
            }

            {
                var steps = NewSteps();
                var pending = RunEarly(steps);
                await steps.ReleaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Equal(new[] { "release" }, steps.Events);
                Assert.False(pending.IsCompleted);
                steps.Released.SetResult(0);
                Assert.Equal(-2, await pending.WaitAsync(TimeSpan.FromSeconds(10)));
                Assert.Equal(new[] { "release" }, steps.Events);
            }

            foreach (var earlyReturn in new[] { false, true })
            {
                var steps = NewSteps();
                var pending = earlyReturn ? RunEarly(steps) : Run(steps, true);
                if (!earlyReturn) steps.Ready.SetResult(0);
                await steps.ReleaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.False(pending.IsCompleted);
                var releaseError = new InvalidOperationException("release failed");
                steps.Released.SetException(releaseError);
                Assert.Same(releaseError, await Record.ExceptionAsync(async () => await pending.WaitAsync(TimeSpan.FromSeconds(10))));
                Assert.Equal(earlyReturn ? new[] { "release" } : new[] { "ready", "release" }, steps.Events);
            }
        });
    }

    public class StepsProxy : DispatchProxy
    {
        public ConcurrentQueue<string> Events { get; } = new();
        public TaskCompletionSource<int> Ready { get; } = Gate();
        public TaskCompletionSource<int> Released { get; } = Gate();
        public TaskCompletionSource<int> ReleaseStarted { get; } = Gate();

        protected override object? Invoke(MethodInfo? method, object?[]? arguments)
        {
            switch (method!.Name)
            {
                case "__dsharp_method_ready":
                    Events.Enqueue("ready");
                    return Ready.Task;
                case "__dsharp_method_released":
                    Events.Enqueue("release");
                    ReleaseStarted.SetResult(0);
                    return Released.Task;
                case "__dsharp_method_mark":
                    Events.Enqueue("mark");
                    return 0;
                default: throw new InvalidOperationException(method.Name);
            }
        }
    }

    private static TaskCompletionSource<int> Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static MethodInfo Method(Type type, string name) => type.GetMethod(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;

    private static async Task WithGenerated(string csharp, Func<Type, Task> verify)
    {
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-async-resource-typed-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "Generated.cs"), csharp);
            File.WriteAllText(Path.Combine(directory, "Generated.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework><AssemblyName>AsyncResourceTypedOutcomeGenerated</AssemblyName><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup></Project>");
            File.WriteAllText(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            File.WriteAllText(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in new[] { "build", "Generated.csproj", "--nologo", "--verbosity", "quiet" }) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Generated resource build timed out."); }
            Assert.True(process.ExitCode == 0, await stdout + await stderr);
            var context = new AssemblyLoadContext("async-resource-typed-" + Guid.NewGuid(), isCollectible: false);
            var assembly = context.LoadFromAssemblyPath(Path.Combine(directory, "bin/Debug/net11.0/AsyncResourceTypedOutcomeGenerated.dll"));
            var type = Assert.Single(assembly.GetTypes(), candidate => candidate.Name == "Demo");
            await verify(type);
        }
        finally { Directory.Delete(directory, true); }
    }
}
