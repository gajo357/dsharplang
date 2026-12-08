using System.Diagnostics;
using System.Text;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class DiagnosticCoordinateBoundaryTests
{
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public async Task EndOfFileDiagnosticUsesUtf16CoordinatesForEachLineEnding(string newline)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var cli = Path.Combine(root.FullName, "src/DSharp.Cli/bin/Release/net11.0/dsharp.dll");
        Assert.True(File.Exists(cli), $"Built CLI missing: {cli}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-coordinate-boundary-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            const string line = "fn broken(): int { 1 // 😀";
            var source = "module Demo" + newline + line;
            var path = Path.Combine(directory, "incomplete.ds");
            await File.WriteAllTextAsync(path, source);
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            var diagnostic = Assert.Single(result.Diagnostics);
            Assert.Equal("DS1002", diagnostic.Code);
            Assert.Equal(path, diagnostic.Path);
            Assert.Equal(new SourceSpan(source.Length, 0, 2, line.Length + 1), diagnostic.Span);
            Assert.Equal(line.EnumerateRunes().Count() + 1, line.Length);
            var expected = $"{path}(2,{line.Length + 1}): {diagnostic.Code}: {diagnostic.Message}{Environment.NewLine}";
            var check = await Run(cli, directory, "check", path);
            Assert.Equal((1, "", expected), check);
            var output = Path.Combine(directory, "out");
            var compile = await Run(cli, directory, "compile", path, output);
            Assert.Equal((1, "", expected), compile);
            Assert.False(Directory.Exists(output));

            var valid = source + newline + "}";
            var validPath = Path.Combine(directory, "valid.ds");
            await File.WriteAllTextAsync(validPath, valid);
            var accepted = DSharpCompiler.Compile(valid, validPath);
            Assert.NotNull(accepted.CSharp);
            Assert.Empty(accepted.Diagnostics);
            Assert.Equal((0, "", ""), await Run(cli, directory, "check", validPath));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static async Task<(int ExitCode, string Stdout, string Stderr)> Run(string cli, string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment.Remove("DSHARP_RUNTIME_ASSEMBLY");
        start.ArgumentList.Add(cli);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start D# CLI.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("D# CLI diagnostic check timed out."); }
        return (process.ExitCode, await stdout, await stderr);
    }
}
