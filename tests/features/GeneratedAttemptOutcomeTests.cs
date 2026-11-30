using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class GeneratedAttemptOutcomeTests
{
    [Fact]
    public async Task ObservedClaimsRetainGeneratedResultsAndPhaseFaults()
    {
        const string source = """
            module Demo
            type Request { value: int }
            interface Gate { async read(): int }
            actor Empty { Handle(message: Request): Unit { () } }
            actor Failure { Handle(message: Request): Result<int, string> { Error("declined") } }
            actor Fault(gate: Gate) { Handle(message: Request): int { await gate.read() } }
            fn isDeclined(value: Result<int, string>): bool {
                match value { Success(_) => false
                    Error(error) => error == "declined" }
            }
            """;
        var compiled = DSharpCompiler.Compile(source, "observed-generated.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0,
            $"Expected generated actors: {string.Join("; ", compiled.Diagnostics)}");
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "DSharp.slnx"))) current = current.Parent;
        var root = current?.FullName ?? throw new InvalidOperationException("Repository root not found.");
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Runtime assembly missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-observed-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), Host);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><AssemblyName>DSR</AssemblyName><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup><ItemGroup><Reference Include=\"DSharp.Runtime\"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Generated host build failed: {build.Output}");
            var execution = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/DSR.dll"));
            Assert.True(execution.ExitCode == 0 && execution.Output.Contains("observed generated results passed"), $"Generated host failed: {execution.Output}");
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
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Generated host timed out."); }
        return (process.ExitCode, await stdout + await stderr);
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;
        using DSharp.Generated;
        static class Program
        {
            static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
            static object Construct(Type type, params object[] args) => Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null, args, null)!;
            static async Task<object> Call(object actor, MethodInfo method, object message)
            {
                var task = (Task)method.Invoke(actor, [message])!;
                await task;
                return task.GetType().GetProperty("Result")!.GetValue(task)!;
            }
            static async Task Main()
            {
                var all = typeof(Program).Assembly.GetTypes();
                var actors = all.Where(t => t.Name.StartsWith("__DSharp_Actor_")).OrderBy(t => t.Name).ToArray();
                Require(actors.Length == 3, "three generated actors");
                var methods = actors.Select(t => t.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!).ToArray();
                var messageType = methods[0].GetParameters().Single().ParameterType;
                var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
                store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
                ClaimedAttempt Claim(string key, byte value)
                {
                    var id = Guid.NewGuid();
                    var request = new TargetedRequest("app", key, TargetedOperation.Dispatch, "target", [value], [1], []);
                    Require(store.Accept(request, id, "worker").Kind == TargetedAcceptKind.Created, "accept");
                    return new ClaimedAttempt(store.Claim("app", key, id, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromSeconds(30)));
                }
                var cleanupGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var cleanupStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var scope = new Scope(async () => { cleanupStarted.SetResult(true); await cleanupGate.Task; });
                var calls = 0;
                Task<AttemptObservation<object>> Start(ClaimedAttempt claim, int index, Scope current, params object[] dependencies) =>
                    claim.Observe<Scope, object, object, object>("worker",
                        record => Activator.CreateInstance(messageType, (int)record.Request.Payload[0])!,
                        _ => ValueTask.FromResult(current), _ => Construct(actors[index], dependencies),
                        (actor, message, _) => { calls++; return Call(actor, methods[index], message); });
                var error = Start(Claim("error", 7), 1, scope);
                await cleanupStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Require(!error.IsCompleted && calls == 1, "generated error awaits cleanup");
                cleanupGate.SetResult(true);
                var observedError = await error.WaitAsync(TimeSpan.FromSeconds(10));
                var predicate = all.SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)).Single(m => m.Name == "isDeclined");
                Require(observedError.HasResult && (bool)predicate.Invoke(null, [observedError.Result])! && observedError.HandleException is null && observedError.CleanupException is null && scope.Releases == 1, "business Result.Error stays a result");
                var unit = await Start(Claim("unit", 8), 0, new Scope(() => Task.CompletedTask));
                Require(unit.HasResult && unit.Result is not null && unit.HandleException is null && calls == 2, "generated Unit stays a result");
                var handleFault = new InvalidOperationException("handle"); var cleanupFault = new InvalidOperationException("cleanup");
                var faultScope = new Scope(() => Task.FromException(cleanupFault));
                var failed = await Start(Claim("fault", 9), 2, faultScope, new Gate(handleFault));
                Require(!failed.HasResult && ReferenceEquals(handleFault, failed.HandleException) && ReferenceEquals(cleanupFault, failed.CleanupException) && faultScope.Releases == 1 && calls == 3, "independent generated Handle and cleanup faults");
                Console.WriteLine("observed generated results passed");
            }
        }
        sealed class Scope(Func<Task> cleanup) : IAsyncDisposable
        {
            public int Releases;
            public async ValueTask DisposeAsync() { Releases++; await cleanup(); }
        }
        sealed class Gate(Exception error) : __DSharp_Interface_0
        {
            public Task<int> __dsharp_method_read() => Task.FromException<int>(error);
        }
        """;
}
