using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class NestedAsyncResourceCleanupTests
{
    [Fact(DisplayName = "Nested asynchronous resource cleanup preserves C# ordering and precedence")]
    public async Task NestedAsyncCleanupIsAwaitedAndPreservesOutcomes()
    {
        const string source = """
            module Demo
            interface Steps {
                acquireInner(): int
                async body(): int
                async innerRelease(): int
                async outerRelease(): int
            }
            resource Outer(steps: Steps) {
                async release(): Unit { let ignored = await steps.outerRelease()
                    () }
            }
            resource Inner(id: int, steps: Steps) {
                async release(): Unit { let ignored = await steps.innerRelease()
                    () }
            }
            async fn run(steps: Steps): int {
                using outer = Outer(steps)
                using inner = Inner(steps.acquireInner(), steps)
                await steps.body()
            }
            """;
        var result = DSharpCompiler.Compile(source, "nested-async-cleanup.ds");
        Assert.True(result.CSharp is not null, string.Join("\n", result.Diagnostics));
        Assert.Empty(result.Diagnostics);
        await WithGenerated(result.CSharp!, async type =>
        {
            var method = Method(type, "run");
            NestedAsyncProxy NewSteps() => (NestedAsyncProxy)DispatchProxy.Create(method.GetParameters()[0].ParameterType, typeof(NestedAsyncProxy));
            Task<int> Run(NestedAsyncProxy steps) => (Task<int>)method.Invoke(null, new object[] { steps })!;

            var steps = NewSteps();
            var pending = Run(steps);
            Assert.Equal(new[] { "acquire", "body" }, steps.Events);
            steps.Body.SetCanceled();
            await steps.InnerStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(new[] { "acquire", "body", "inner" }, steps.Events);
            Assert.False(pending.IsCompleted);
            steps.Inner.SetResult(0);
            await steps.OuterStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(new[] { "acquire", "body", "inner", "outer" }, steps.Events);
            Assert.False(pending.IsCompleted);
            steps.Outer.SetResult(0);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pending.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.True(pending.IsCanceled);

            foreach (var outerFails in new[] { false, true })
            {
                steps = NewSteps();
                pending = Run(steps);
                var bodyError = new InvalidOperationException("body");
                var innerError = new ArgumentException("inner cleanup");
                var outerError = new ApplicationException("outer cleanup");
                steps.Body.SetException(bodyError);
                await steps.InnerStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.False(steps.OuterStarted.Task.IsCompleted);
                steps.Inner.SetException(innerError);
                await steps.OuterStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.False(pending.IsCompleted);
                if (outerFails) steps.Outer.SetException(outerError);
                else steps.Outer.SetResult(0);
                var observed = await Record.ExceptionAsync(async () => await pending.WaitAsync(TimeSpan.FromSeconds(10)));
                Assert.Same(outerFails ? outerError : innerError, observed);
                Assert.Equal(new[] { "acquire", "body", "inner", "outer" }, steps.Events);
            }

            steps = NewSteps();
            var acquisitionError = new InvalidOperationException("inner acquisition");
            steps.AcquisitionError = acquisitionError;
            pending = Run(steps);
            await steps.OuterStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(new[] { "acquire", "outer" }, steps.Events);
            Assert.False(pending.IsCompleted);
            steps.Outer.SetResult(0);
            Assert.Same(acquisitionError, await Record.ExceptionAsync(async () => await pending.WaitAsync(TimeSpan.FromSeconds(10))));
            Assert.Equal(new[] { "acquire", "outer" }, steps.Events);
        });
    }

    public class NestedAsyncProxy : DispatchProxy
    {
        public ConcurrentQueue<string> Events { get; } = new();
        public TaskCompletionSource<int> Body { get; } = Gate();
        public TaskCompletionSource<int> Inner { get; } = Gate();
        public TaskCompletionSource<int> Outer { get; } = Gate();
        public TaskCompletionSource<int> InnerStarted { get; } = Gate();
        public TaskCompletionSource<int> OuterStarted { get; } = Gate();
        public Exception? AcquisitionError { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? arguments)
        {
            switch (targetMethod!.Name)
            {
                case "__dsharp_method_acquireInner":
                    Events.Enqueue("acquire");
                    if (AcquisitionError is not null) throw AcquisitionError;
                    return 1;
                case "__dsharp_method_body":
                    Events.Enqueue("body");
                    return Body.Task;
                case "__dsharp_method_innerRelease":
                    Events.Enqueue("inner");
                    InnerStarted.SetResult(0);
                    return Inner.Task;
                case "__dsharp_method_outerRelease":
                    Events.Enqueue("outer");
                    OuterStarted.SetResult(0);
                    return Outer.Task;
                default: throw new InvalidOperationException(targetMethod.Name);
            }
        }
    }

    private static TaskCompletionSource<int> Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static MethodInfo Method(Type type, string name) => type.GetMethod(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;

    private static async Task WithGenerated(string csharp, Func<Type, Task> verify, string module = "Demo")
    {
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-scoped-resource-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "Generated.cs"), csharp);
            File.WriteAllText(Path.Combine(directory, "Generated.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework><AssemblyName>NestedAsyncCleanupGenerated</AssemblyName><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup></Project>");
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
            var context = new AssemblyLoadContext("nested-async-cleanup-" + Guid.NewGuid(), isCollectible: false);
            var assembly = context.LoadFromAssemblyPath(Path.Combine(directory, "bin/Debug/net11.0/NestedAsyncCleanupGenerated.dll"));
            var type = Assert.Single(assembly.GetTypes(), candidate => candidate.Name == module);
            await verify(type);
        }
        finally { Directory.Delete(directory, true); }
    }
}
