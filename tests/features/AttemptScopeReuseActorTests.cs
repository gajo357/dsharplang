using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class AttemptScopeReuseActorTests
{
    [Fact]
    public async Task DuplicateScopeCannotStartAnotherGeneratedActor()
    {
        const string source = """
            module Demo
            type Request { value: int }
            actor Worker { Handle(message: Request): int { message.value + 1 } }
            """;
        var compiled = DSharpCompiler.Compile(source, "attempt-scope-reuse.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("\n", compiled.Diagnostics));
        Assert.Single(compiled.Actors);
        var root = RepositoryRoot();
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-scope-actor-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), HostProgram);
            var escaped = SecurityElement.Escape(runtime);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><AssemblyName>DSR</AssemblyName><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup><ItemGroup><Reference Include=\"DSharp.Runtime\"><HintPath>{escaped}</HintPath></Reference></ItemGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Generated host build failed: {build.Output}");
            var execution = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/DSR.dll"));
            Assert.True(execution.ExitCode == 0, $"Generated host failed: {execution.Output}");
            Assert.Contains("scope reuse guard passed", execution.Output);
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
        using DSharp.Runtime;

        static class Program
        {
            private sealed class Scope : IAsyncDisposable
            {
                public int Disposals;
                public ValueTask DisposeAsync() { Disposals++; return ValueTask.CompletedTask; }
            }
            static void Require(bool value, string message) { if (!value) throw new Exception(message); }
            static async Task Main()
            {
                var actorType = typeof(Program).Assembly.GetTypes().Single(t => t.Name == "__DSharp_Actor_0");
                var method = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Require(actorType.IsNestedAssembly && !method.IsPublic, "actor and Handle remain internal");
                var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
                store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
                ClaimedAttempt Claim(string name)
                {
                    var id = Guid.NewGuid();
                    var request = new TargetedRequest("app", name, TargetedOperation.Dispatch, "target", [7], [1], []);
                    Require(store.Accept(request, id, "worker").Kind == TargetedAcceptKind.Created, "accept");
                    return new ClaimedAttempt(store.Claim("app", name, id, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromSeconds(30)));
                }
                object Message(TargetedRecord record) => Activator.CreateInstance(method.GetParameters()[0].ParameterType, (int)record.Request.Payload[0])!;
                var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var finish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var scope = new Scope(); var actors = 0; var handles = 0;
                object Create(Scope _) { actors++; return Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [], null)!; }
                async Task<int> Handle(object actor, object message, CancellationToken _)
                {
                    handles++; entered.TrySetResult(true); await finish.Task;
                    return await (Task<int>)method.Invoke(actor, [message])!;
                }
                var owner = Claim("one").Run<Scope, object, object, int>("worker", Message, _ => ValueTask.FromResult(scope), Create, Handle);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                var duplicate = await Claim("two").Observe<Scope, object, object, int>("worker", Message,
                    _ => ValueTask.FromResult(scope), Create, Handle).WaitAsync(TimeSpan.FromSeconds(10));
                Require(!duplicate.HasResult && duplicate.SetupException is InvalidOperationException && duplicate.HandleException is null,
                    "duplicate scope must fail before actor construction");
                Require(actors == 1 && handles == 1 && scope.Disposals == 0 && !owner.IsCompleted, "owner remains isolated");
                finish.TrySetResult(true);
                Require(await owner.WaitAsync(TimeSpan.FromSeconds(10)) == 8 && scope.Disposals == 1, "owner completes and releases once");
                Console.WriteLine("scope reuse guard passed");
            }
        }
        """;
}
