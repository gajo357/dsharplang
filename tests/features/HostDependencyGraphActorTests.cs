using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class HostDependencyGraphActorTests
{
    [Fact]
    public async Task TestHostValidatesBeforeCallingGeneratedActor()
    {
        const string source = """
            module Demo
            type Request { value: int }
            actor Worker { Handle(message: Request): int { message.value + 1 } }
            """;
        var compiled = DSharpCompiler.Compile(source, "graph-actor.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        Assert.Single(compiled.Actors);
        var root = RepositoryRoot();
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-host-graph-" + Guid.NewGuid().ToString("N"));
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
            Assert.True(build.ExitCode == 0, $"Graph test host build failed: {build.Output}");
            var execution = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/DSR.dll"));
            Assert.True(execution.ExitCode == 0, $"Graph test host failed: {execution.Output}");
            Assert.Contains("graph test host passed", execution.Output);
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
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Graph test host timed out."); }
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
                var actorType = typeof(Program).Assembly.GetTypes().Single(t => t.Name == "__DSharp_Actor_0");
                var method = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var calls = 0;
                async Task<int> Run(IReadOnlyList<IReadOnlyList<int>> edges)
                {
                    if (!HostDependencyGraph.TryCreate(edges, out _, out _)) return -1;
                    calls++;
                    var actor = Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [], null)!;
                    var message = Activator.CreateInstance(method.GetParameters()[0].ParameterType, 41)!;
                    return await (Task<int>)method.Invoke(actor, [message])!;
                }
                Require(await Run([[1], [0]]) == -1 && calls == 0, "cycle cannot reach the test callback");
                Require(await Run([[2], []]) == -1 && calls == 0, "missing edge cannot reach the test callback");
                Require(await Run([[], [0]]) == 42 && calls == 1, "valid control executes once");
                Console.WriteLine("graph test host passed");
            }
        }
        """;
}
