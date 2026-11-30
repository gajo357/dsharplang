using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.Loader;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class AsyncPartialTimingTests
{
    [Fact]
    public async Task AsyncPartialCapturesOnceAndStartsEachBodyOnlyWhenSaturated()
    {
        const string source = """
            module Demo
            async fn compute(bound: int, mark: (int) -> int, gate: Task<int>): int {
                let entered = mark(2)
                let value = await gate
                bound + entered + value
            }
            fn form(mark: (int) -> int): (Task<int>) -> Task<int> {
                compute(mark(1), mark)
            }
            """;
        var compiled = DSharpCompiler.Compile(source, "async-partial-timing.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0,
            string.Join("\n", compiled.Diagnostics));
        await WithGenerated(compiled.CSharp!, async type =>
        {
            var events = new List<int>();
            var form = type.GetMethod("form", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            var parameter = Expression.Parameter(typeof(int), "value");
            Func<int, int> record = value => { events.Add(value); return value; };
            var mark = Expression.Lambda(form.GetParameters()[0].ParameterType,
                Expression.Invoke(Expression.Constant(record), parameter), parameter).Compile();
            var partial = Assert.IsAssignableFrom<Delegate>(form.Invoke(null, [mark]));
            Assert.Equal(new[] { 1 }, events);

            var first = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var second = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var firstCall = Assert.IsAssignableFrom<Task<int>>(partial.DynamicInvoke(first.Task));
            var secondCall = Assert.IsAssignableFrom<Task<int>>(partial.DynamicInvoke(second.Task));
            Assert.Equal(new[] { 1, 2, 2 }, events);
            Assert.False(firstCall.IsCompleted);
            Assert.False(secondCall.IsCompleted);
            second.SetResult(40);
            Assert.Equal(43, await secondCall.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.False(firstCall.IsCompleted);
            first.SetResult(10);
            Assert.Equal(13, await firstCall.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Equal(new[] { 1, 2, 2 }, events);

            var faultGate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var faulted = Assert.IsAssignableFrom<Task<int>>(partial.DynamicInvoke(faultGate.Task));
            var fault = new InvalidOperationException("controlled gate fault");
            faultGate.SetException(fault);
            Assert.Same(fault, await Assert.ThrowsAsync<InvalidOperationException>(
                async () => await faulted.WaitAsync(TimeSpan.FromSeconds(10))));
            Assert.Equal(new[] { 1, 2, 2, 2 }, events);
        });
    }

    private static async Task WithGenerated(string csharp, Func<Type, Task> verify)
    {
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-async-partial-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), csharp);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { "build", "Generated.csproj", "--nologo", "--verbosity", "quiet" }) start.ArgumentList.Add(arg);
            using var build = Process.Start(start)!;
            var stdout = build.StandardOutput.ReadToEndAsync(); var stderr = build.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            try { await build.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { build.Kill(true); throw new TimeoutException("Generated async partial build timed out."); }
            Assert.True(build.ExitCode == 0, await stdout + await stderr);
            var context = new AssemblyLoadContext("async-partial-" + Guid.NewGuid(), isCollectible: true);
            try
            {
                var assembly = context.LoadFromAssemblyPath(Path.Combine(directory, "bin/Debug/net11.0/Generated.dll"));
                await verify(assembly.GetType("DSharp.Generated.Demo")!);
            }
            finally { context.Unload(); }
        }
        finally { Directory.Delete(directory, true); }
    }
}
