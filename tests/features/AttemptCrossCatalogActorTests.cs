using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class AttemptCrossCatalogActorTests
{
    [Fact]
    public async Task DifferentCatalogsRejectReuseOfGeneratedActor()
    {
        const string source = """
            module Demo
            type Request { value: int }
            actor First { Handle(message: Request): int { message.value + 1 } }
            actor Second { Handle(message: Request): int { message.value + 100 } }
            """;
        var compiled = DSharpCompiler.Compile(source, "selected-attempt-recipe.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0,
            $"Expected generated actors: {string.Join("; ", compiled.Diagnostics)}");
        Assert.Equal(new[] { "First", "Second" }, compiled.Actors.Select(actor => actor.Name));
        var root = RepositoryRoot();
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-cross-catalog-" + Guid.NewGuid().ToString("N"));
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
            Assert.Contains("cross catalog actor guard passed", execution.Output);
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
            static void Require(bool value, string message) { if (!value) throw new Exception(message); }
            static async Task Main()
            {
                var types = typeof(Program).Assembly.GetTypes();
                var firstType = types.Single(t => t.Name == "__DSharp_Actor_0");
                var secondType = types.Single(t => t.Name == "__DSharp_Actor_1");
                var firstHandle = firstType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var secondHandle = secondType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Require(firstType.IsNestedAssembly && secondType.IsNestedAssembly && !firstHandle.IsPublic && !secondHandle.IsPublic, "actors and Handle remain internal");
                var calls = 0;
                var shared = Activator.CreateInstance(firstType, BindingFlags.Instance | BindingFlags.NonPublic, null, [], null)!;
                object Message(TargetedRecord record) => Activator.CreateInstance(firstHandle.GetParameters()[0].ParameterType, (int)record.Request.Payload[0])!;
                var numbers = new AttemptExecutionCatalog<int>([
                    AttemptExecutionRecipe<int>.Create<object, object>("number", Message,
                        (_, _, _) => ValueTask.CompletedTask, (_, _) => shared,
                        (actor, message, _) => { calls++; return (Task<int>)firstHandle.Invoke(actor, [message])!; })
                ]);
                var strings = new AttemptExecutionCatalog<string>([
                    AttemptExecutionRecipe<string>.Create<object, object>("string", Message,
                        (_, _, _) => ValueTask.CompletedTask, (_, _) => shared,
                        async (actor, message, _) => { calls++; return (await (Task<int>)firstHandle.Invoke(actor, [message])!).ToString(); })
                ]);
                var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
                store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
                ClaimedAttempt Claim(string submission, string selection)
                {
                    var id = Guid.NewGuid();
                    var request = new TargetedRequest("app", submission, TargetedOperation.Dispatch, "target", [7], [1], []);
                    Require(store.Accept(request, id, selection).Kind == TargetedAcceptKind.Created, "accept");
                    return new ClaimedAttempt(store.Claim("app", submission, id, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromSeconds(30)));
                }
                var first = await numbers.Observe(Claim("one", "number")).WaitAsync(TimeSpan.FromSeconds(10));
                Require(first.HasResult && first.Result == 8, "first generated actor succeeds");
                var duplicate = await strings.Observe(Claim("two", "string")).WaitAsync(TimeSpan.FromSeconds(10));
                Require(!duplicate.HasResult && duplicate.SetupException is InvalidOperationException && duplicate.HandleException is null,
                    "second result-type catalog rejects the same actor");
                Require(calls == 1, "only one generated Handle executes");
                Console.WriteLine("cross catalog actor guard passed");
            }
        }
        """;
}
