using System.Diagnostics;
using System.Reflection;
using System.Text;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class BackendBuildReportingTests
{
    private const string Failure = "DS0002: Backend build failed; generated output may be incomplete.";

    [Fact]
    public async Task CliSeparatesBackendFailureFromSourceDiagnostics()
    {
        var cli = CliPath();
        var directory = NewDirectory();
        try
        {
            var source = Path.Combine(directory, "valid.ds");
            var invalid = Path.Combine(directory, "invalid.ds");
            await File.WriteAllTextAsync(source, "module Demo\nfn answer(): int { 42 }\n");
            const string badSource = "module Demo\nfn answer(): int { missing }\n";
            await File.WriteAllTextAsync(invalid, badSource);
            var missingSdk = Path.Combine(directory, "missing-sdk");

            var check = await Cli(cli, directory, missingSdk, "check", source);
            Assert.Equal(0, check.ExitCode);
            Assert.Equal("", check.Stdout);
            Assert.Equal("", check.Stderr);

            var output = Path.Combine(directory, "failed output");
            Directory.CreateDirectory(output);
            var unrelated = Path.Combine(output, "keep.txt");
            await File.WriteAllTextAsync(unrelated, "preserve");
            var failed = await Cli(cli, directory, missingSdk, "compile", source, output);
            Assert.Equal(1, failed.ExitCode);
            Assert.Equal("", failed.Stdout);
            Assert.Equal(Failure + Environment.NewLine, failed.Stderr);
            Assert.Equal("preserve", await File.ReadAllTextAsync(unrelated));
            Assert.True(File.Exists(Path.Combine(output, "Generated.cs")));

            var detailed = await Cli(cli, directory, missingSdk, "compile", "--show-backend-output", source, Path.Combine(directory, "details"));
            Assert.Equal(1, detailed.ExitCode);
            Assert.Equal("", detailed.Stdout);
            Assert.StartsWith(Failure + Environment.NewLine, detailed.Stderr);
            Assert.Contains("--- backend stdout ---", detailed.Stderr);
            Assert.Contains("MSB4236", detailed.Stderr);

            var diagnostic = Assert.Single(DSharpCompiler.Compile(badSource, invalid).Diagnostics);
            var expected = $"{diagnostic.Path}({diagnostic.Span.Line},{diagnostic.Span.Column}): {diagnostic.Code}: {diagnostic.Message}{Environment.NewLine}";
            var rejectedOutput = Path.Combine(directory, "rejected");
            var rejected = await Cli(cli, directory, missingSdk, "compile", "--show-backend-output", invalid, rejectedOutput);
            Assert.Equal(1, rejected.ExitCode);
            Assert.Equal("", rejected.Stdout);
            Assert.Equal(expected, rejected.Stderr);
            Assert.False(Directory.Exists(rejectedOutput));

            var success = await Cli(cli, directory, null, "compile", source, Path.Combine(directory, "success"));
            Assert.Equal(0, success.ExitCode);
            Assert.Contains("Build succeeded.", success.Stdout);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task RunnerDrainsBothStreamsBoundsFailureAndPreservesSuccess()
    {
        var cli = CliPath();
        var directory = NewDirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Probe.csproj"),
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"),
                "Console.Out.Write(new string('o', 300000)); Console.Error.Write(new string('e', 300000)); return args[0] == \"ok\" ? 0 : 7;");
            var build = await ProcessOutput(Start("dotnet", directory, "build", "Probe.csproj", "--nologo"));
            Assert.True(build.ExitCode == 0, build.Stdout + build.Stderr);
            var probe = Path.Combine(directory, "bin/Debug/net11.0/Probe.dll");
            var assembly = Assembly.LoadFrom(cli);
            var method = assembly.GetType("BackendBuildRunner", throwOnError: true)!
                .GetMethod("RunAsync", BindingFlags.Static | BindingFlags.NonPublic)!;

            async Task<(int ExitCode, string Stdout, string Stderr)> Run(ProcessStartInfo start, bool show)
            {
                using var stdout = new MemoryStream();
                using var stderr = new MemoryStream();
                var task = (Task<int>)method.Invoke(null, [start, show, stdout, stderr])!;
                var result = await task.WaitAsync(TimeSpan.FromSeconds(90));
                return (result, Encoding.UTF8.GetString(stdout.ToArray()), Encoding.UTF8.GetString(stderr.ToArray()));
            }

            var hidden = await Run(Start("dotnet", directory, probe, "fail"), false);
            Assert.Equal(1, hidden.ExitCode);
            Assert.Equal("", hidden.Stdout);
            Assert.Equal(Failure + Environment.NewLine, hidden.Stderr);

            var shown = await Run(Start("dotnet", directory, probe, "fail"), true);
            Assert.Equal(1, shown.ExitCode);
            Assert.Equal("", shown.Stdout);
            Assert.StartsWith(Failure + Environment.NewLine, shown.Stderr);
            var stdoutHeader = "--- backend stdout ---" + Environment.NewLine;
            var stdoutMarker = Environment.NewLine + "[backend stdout truncated]" + Environment.NewLine;
            var stderrHeader = "--- backend stderr ---" + Environment.NewLine;
            var stderrMarker = Environment.NewLine + "[backend stderr truncated]" + Environment.NewLine;
            var stdoutStart = shown.Stderr.IndexOf(stdoutHeader, StringComparison.Ordinal) + stdoutHeader.Length;
            var stdoutEnd = shown.Stderr.IndexOf(stdoutMarker, stdoutStart, StringComparison.Ordinal);
            Assert.True(stdoutStart >= stdoutHeader.Length && stdoutEnd >= stdoutStart);
            var stderrStart = shown.Stderr.IndexOf(stderrHeader, stdoutEnd, StringComparison.Ordinal) + stderrHeader.Length;
            var stderrEnd = shown.Stderr.IndexOf(stderrMarker, stderrStart, StringComparison.Ordinal);
            Assert.True(stderrStart >= stderrHeader.Length && stderrEnd >= stderrStart);
            Assert.Equal(256 * 1024, stdoutEnd - stdoutStart);
            Assert.Equal(256 * 1024, stderrEnd - stderrStart);
            Assert.True(shown.Stderr[stdoutStart..stdoutEnd].All(character => character == 'o'));
            Assert.True(shown.Stderr[stderrStart..stderrEnd].All(character => character == 'e'));

            var success = await Run(Start("dotnet", directory, probe, "ok"), false);
            Assert.Equal(0, success.ExitCode);
            Assert.Equal(new string('o', 300000), success.Stdout);
            Assert.Equal(new string('e', 300000), success.Stderr);

            var notStarted = await Run(Start(Path.Combine(directory, "missing-backend"), directory), true);
            Assert.Equal(1, notStarted.ExitCode);
            Assert.Equal("", notStarted.Stdout);
            Assert.Equal(Failure + Environment.NewLine, notStarted.Stderr);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static string CliPath()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "DSharp.slnx"))) current = current.Parent;
        return Path.Combine(current?.FullName ?? throw new InvalidOperationException("Repository root was not found."), "src/DSharp.Cli/bin/Release/net11.0/dsharp.dll");
    }

    private static string NewDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "dsharp backend reporting " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static ProcessStartInfo Start(string executable, string directory, params string[] args)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = directory, UseShellExecute = false };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        return start;
    }

    private static Task<(int ExitCode, string Stdout, string Stderr)> Cli(string cli, string directory, string? sdkPath, params string[] args)
    {
        var start = Start("dotnet", directory, [cli, .. args]);
        if (sdkPath is null) start.Environment.Remove("MSBuildSDKsPath");
        else start.Environment["MSBuildSDKsPath"] = sdkPath;
        start.Environment.Remove("DSHARP_RUNTIME_ASSEMBLY");
        return ProcessOutput(start);
    }

    private static async Task<(int ExitCode, string Stdout, string Stderr)> ProcessOutput(ProcessStartInfo start)
    {
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start process.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Process timed out."); }
        return (process.ExitCode, await stdout, await stderr);
    }
}
