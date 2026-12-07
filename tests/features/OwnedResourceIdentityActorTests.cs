using System.Diagnostics;
using System.Security;
using System.Text.RegularExpressions;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class OwnedResourceIdentityActorTests
{
    [Fact]
    public async Task DuplicateOwnedResourceCannotStartASecondGeneratedActor()
    {
        const string source = """
            module Demo
            type Request { value: int }
            interface Gate {
                async wait(): int
                async released(): int
            }
            resource Item(gate: Gate) {
                async read(): int { await gate.wait() }
                async release(): Unit { let ignored = await gate.released()
                    () }
            }
            actor Worker(item: Item) {
                Handle(message: Request): int {
                    let value = await item.read()
                    message.value + value
                }
            }
            """;
        var compiled = DSharpCompiler.Compile(source, "owned-resource-identity.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("\n", compiled.Diagnostics));
        Assert.Single(compiled.Actors);
        var gate = Regex.Match(compiled.CSharp!, @"public interface (?<name>[A-Za-z_][A-Za-z0-9_]*)\s*\{[^}]*__dsharp_method_wait\(", RegexOptions.Singleline);
        Assert.True(gate.Success, "Generated gate interface not found.");
        var runtime = Path.Combine(RepositoryRoot(), "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-owned-resource-actor-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), HostProgram.Replace("GATE_INTERFACE", gate.Groups["name"].Value, StringComparison.Ordinal));
            var escaped = SecurityElement.Escape(runtime);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><AssemblyName>DSR</AssemblyName><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup><ItemGroup><Reference Include=\"DSharp.Runtime\"><HintPath>{escaped}</HintPath></Reference></ItemGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Generated host build failed: {build.Output}");
            var execution = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/DSR.dll"));
            Assert.True(execution.ExitCode == 0, $"Generated host failed: {execution.Output}");
            Assert.Contains("owned resource guard passed", execution.Output);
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
                var actorType = types.Single(t => t.Name == "__DSharp_Actor_0");
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var resourceContract = actorType.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single().GetParameters().Single().ParameterType;
                var resourceType = types.Single(t => t.IsClass && !t.IsAbstract && resourceContract.IsAssignableFrom(t));
                var release = resourceType.GetMethod("__dsharp_method_release")!;
                var gate = new Gate();
                var resource = Activator.CreateInstance(resourceType, gate)!;
                var actors = 0; var handles = 0; var releases = 0;
                object Message(int value) => Activator.CreateInstance(handle.GetParameters()[0].ParameterType, value)!;
                async Task<AttemptObservation<int>> Start(int value)
                {
                    return await ScopedAttemptExecutor.ObserveOwned<object, object, int>(Message(value),
                        async (scope, ct) =>
                        {
                            await scope.AcquireAsync(_ => ValueTask.FromResult(resource), owned =>
                            {
                                Interlocked.Increment(ref releases);
                                return new ValueTask((Task)release.Invoke(owned, null)!);
                            }, ct);
                        },
                        _ => { Interlocked.Increment(ref actors); return Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [resource], null)!; },
                        (actor, message, _) => { Interlocked.Increment(ref handles); return (Task<int>)handle.Invoke(actor, [message])!; });
                }
                var owner = Start(7);
                await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                var duplicate = await Start(9).WaitAsync(TimeSpan.FromSeconds(10));
                Require(!duplicate.HasResult && duplicate.SetupException is InvalidOperationException && duplicate.HandleException is null,
                    "duplicate ownership must fail during setup");
                Require(actors == 1 && handles == 1 && releases == 0 && !owner.IsCompleted, "owner must remain active");
                gate.Continue.TrySetResult(5);
                var completed = await owner.WaitAsync(TimeSpan.FromSeconds(10));
                Require(completed.HasResult && completed.Result == 12 && completed.SetupException is null &&
                    completed.HandleException is null && completed.CleanupException is null, "owner result");
                Require(actors == 1 && handles == 1 && releases == 1 && gate.Releases == 1, "one actor and release");
                Console.WriteLine("owned resource guard passed");
            }
        }
        sealed class Gate : GATE_INTERFACE
        {
            public readonly TaskCompletionSource<bool> Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource<int> Continue = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public int Releases;
            public Task<int> __dsharp_method_wait() { Entered.TrySetResult(true); return Continue.Task; }
            public Task<int> __dsharp_method_released() { Interlocked.Increment(ref Releases); return Task.FromResult(0); }
        }
        """;
}
