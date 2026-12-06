using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.Loader;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class AsyncLambdaLocalControlTests
{
    [Fact]
    public async Task SuspendedInvocationsKeepReturnAndPropagationLocal()
    {
        const string source = """
            module Demo
            fn positive(value: int): Result<int, string> {
                if value > 0 { Success(value) } else { Error("negative") }
            }
            async fn run(mark: (int) -> Unit, input: Task<int>, offset: int): int {
                let callback: ((int) -> Unit, Task<int>) -> Task<Result<int, string>> = async (note, pending) => {
                    note(1)
                    let value = await pending
                    note(2)
                    let accepted = positive(value)?
                    note(3)
                    if accepted == 7 { return Success(accepted + offset) }
                    note(4)
                    Success(accepted + offset)
                }
                let result = await callback(mark, input)
                mark(5)
                match result { Success(value) => value
                               Error(_) => -1 }
            }
            """;
        var compilation = DSharpCompiler.Compile(source, "async-local-control.ds");
        Assert.True(compilation.CSharp is not null && compilation.Diagnostics.Count == 0, string.Join("; ", compilation.Diagnostics));
        await WithGenerated(compilation.CSharp!, async module =>
        {
            var method = module.GetMethod("run", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            var callbackType = method.GetParameters()[0].ParameterType;
            var successEvents = new ConcurrentQueue<int>();
            var errorEvents = new ConcurrentQueue<int>();
            var normalEvents = new ConcurrentQueue<int>();
            var successGate = Gate();
            var errorGate = Gate();
            var normalGate = Gate();
            var success = Run(method, callbackType, successEvents, successGate.Task, 1);
            var error = Run(method, callbackType, errorEvents, errorGate.Task, 100);
            var normal = Run(method, callbackType, normalEvents, normalGate.Task, 2);
            Assert.Equal(new[] { 1 }, successEvents.ToArray());
            Assert.Equal(new[] { 1 }, errorEvents.ToArray());
            Assert.Equal(new[] { 1 }, normalEvents.ToArray());
            Assert.False(success.IsCompleted);
            Assert.False(error.IsCompleted);
            Assert.False(normal.IsCompleted);
            errorGate.SetResult(-1);
            Assert.Equal(-1, await error.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Equal(new[] { 1, 2, 5 }, errorEvents.ToArray());
            Assert.False(success.IsCompleted);
            Assert.Equal(new[] { 1 }, successEvents.ToArray());
            normalGate.SetResult(4);
            Assert.Equal(6, await normal.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, normalEvents.ToArray());
            Assert.False(success.IsCompleted);
            successGate.SetResult(7);
            Assert.Equal(8, await success.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Equal(new[] { 1, 2, 3, 5 }, successEvents.ToArray());

            var faultEvents = new ConcurrentQueue<int>();
            var faultGate = Gate();
            var fault = Run(method, callbackType, faultEvents, faultGate.Task, 1);
            faultGate.SetException(new InvalidOperationException("controlled fault"));
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(async () => await fault.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Equal("controlled fault", failure.Message);
            Assert.Equal(new[] { 1 }, faultEvents.ToArray());

            var cancelEvents = new ConcurrentQueue<int>();
            var cancelGate = Gate();
            var cancelled = Run(method, callbackType, cancelEvents, cancelGate.Task, 1);
            cancelGate.SetCanceled();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await cancelled.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.True(cancelled.IsCanceled);
            Assert.Equal(new[] { 1 }, cancelEvents.ToArray());
        });
    }

    [Fact]
    public void LambdaErrorTypesAndBuilderCapturesRemainChecked()
    {
        (string Body, string Code)[] invalid = [
            ("fn bad(): () -> Task<Result<int, string>> { async () => { let value: Result<int, bool> = Error(false)\n let number = value?\n Success(number) } }", "DS2025"),
            ("fn bad(): Unit { let values = MutableList<int>()\n let callback: () -> Task<Unit> = async () => values.add(1)\n () }", "DS2026")
        ];
        foreach (var (body, code) in invalid)
        {
            var compilation = DSharpCompiler.Compile("module Demo\n" + body, "async-local-control-invalid.ds");
            Assert.Null(compilation.CSharp);
            Assert.NotEmpty(compilation.Diagnostics);
            Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
            Assert.All(compilation.Diagnostics, diagnostic => Assert.Equal("async-local-control-invalid.ds", diagnostic.Path));
            Assert.DoesNotContain(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("DS1", StringComparison.Ordinal));
        }
    }

    private static TaskCompletionSource<int> Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static Task<int> Run(MethodInfo method, Type callbackType, ConcurrentQueue<int> events, Task<int> gate, int offset)
    {
        var parameter = Expression.Parameter(typeof(int), "value");
        Action<int> record = events.Enqueue;
        var body = Expression.Block(Expression.Invoke(Expression.Constant(record), parameter), Expression.Default(callbackType.GetMethod("Invoke")!.ReturnType));
        var callback = Expression.Lambda(callbackType, body, parameter).Compile();
        return (Task<int>)method.Invoke(null, [callback, gate, offset])!;
    }

    private static async Task WithGenerated(string csharp, Func<Type, Task> verify)
    {
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-async-local-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), csharp);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in new[] { "build", "Generated.csproj", "--nologo", "--verbosity", "quiet" }) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Generated async-local build timed out."); }
            Assert.True(process.ExitCode == 0, await stdout + await stderr);
            var context = new AssemblyLoadContext("async-local-" + Guid.NewGuid(), isCollectible: true);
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
