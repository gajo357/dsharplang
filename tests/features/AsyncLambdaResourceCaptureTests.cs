using System.Diagnostics;
using System.Text.RegularExpressions;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class AsyncLambdaResourceCaptureTests
{
    private const string Declarations = """
        module Demo
        interface Tracker { mark(value: int): int }
        resource Cursor(tracker: Tracker) {
            read(): int { 7 }
            release(): Unit { let ignored = tracker.mark(1)
                () }
        }
        """;

    [Fact]
    public async Task AsyncClosuresCaptureValuesButNotScopedHandles()
    {
        var invalid = new[]
        {
            "fn escaped(tracker: Tracker): (Task<int>) -> Task<int> { using item = Cursor(tracker)\n async (pending: Task<int>) => { let value = await pending\n item.read() + value } }",
            "async fn immediate(tracker: Tracker): int { using item = Cursor(tracker)\n let callback: () -> Task<int> = async () => item.read()\n await callback() }",
            "fn nested(tracker: Tracker): (Task<int>) -> Task<int> { using item = Cursor(tracker)\n async (pending: Task<int>) => { let nested: () -> int = () => item.read()\n let value = await pending\n nested() + value } }"
        };
        foreach (var body in invalid)
        {
            var result = DSharpCompiler.Compile(Declarations + "\n" + body, "async-resource-capture.ds");
            Assert.Null(result.CSharp);
            Assert.Contains(result.Diagnostics, d => d.Code is "DS2026" or "DS2041");
            Assert.All(result.Diagnostics, d => Assert.Equal("async-resource-capture.ds", d.Path));
        }

        const string safe = """
            fn make(tracker: Tracker): (Task<int>) -> Task<int> {
                using item = Cursor(tracker)
                let saved = item.read()
                async (pending: Task<int>) => {
                    let value = await pending
                    saved + value
                }
            }
            """;
        var compiled = DSharpCompiler.Compile(Declarations + "\n" + safe, "async-resource-value.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0,
            $"Expected safe immutable value capture: {string.Join("; ", compiled.Diagnostics)}");
        var tracker = Regex.Match(compiled.CSharp!, @"public interface (?<name>[A-Za-z_][A-Za-z0-9_]*)\s*\{[^}]*__dsharp_method_mark\(", RegexOptions.Singleline);
        Assert.True(tracker.Success, "Generated tracker interface not found.");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-async-resource-capture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), Host.Replace("TRACKER_INTERFACE", tracker.Groups["name"].Value, StringComparison.Ordinal));
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Generated host build failed: {build.Output}");
            var execution = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/Generated.dll"));
            Assert.True(execution.ExitCode == 0 && execution.Output.Contains("async resource capture passed"),
                $"Generated host failed: {execution.Output}");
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
        using DSharp.Generated;
        static class Program
        {
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
            static async Task Main()
            {
                var tracker = new Tracker();
                var callback = Demo.make(tracker);
                Require(tracker.Releases == 1, "resource released once before the closure is returned");
                var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
                var pending = callback(gate.Task);
                Require(!pending.IsCompleted && tracker.Releases == 1, "closure suspends after resource cleanup");
                gate.SetResult(35);
                Require(await pending.WaitAsync(TimeSpan.FromSeconds(10)) == 42, "immutable value survives suspension");
                Require(tracker.Releases == 1, "closure does not reacquire or release the resource");
                Console.WriteLine("async resource capture passed");
            }
        }
        sealed class Tracker : TRACKER_INTERFACE
        {
            public int Releases;
            public int __dsharp_method_mark(int value) { Releases++; return value; }
        }
        """;
}
