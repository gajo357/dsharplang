using System.Diagnostics;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorDispatcherCliDiagnosticsTests
{
    [Fact]
    public async Task DispatcherRejectionsMatchTheCliAndPreventOutput()
    {
        var root = RepositoryRoot();
        var cli = Path.Combine(root, "src/DSharp.Cli/bin/Release/net11.0/dsharp.dll");
        Assert.True(File.Exists(cli), $"Built CLI missing: {cli}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-dispatch-diagnostics-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            const string common = "module Demo\ntype Request { value: int }\nactor Worker { Handle(message: Request): int { message.value } }\n";
            var unknown = new SourceFile(Path.Combine(directory, "unknown.ds"), common +
                "async fn use(): int { await Invoke<Missing>(Request { value = 1 }) }\n");
            var mismatch = new SourceFile(Path.Combine(directory, "mismatch.ds"), common +
                "async fn use(): int { await Invoke<Worker>(1) }\n");
            var targetless = new SourceFile(Path.Combine(directory, "targetless.ds"), common +
                "async fn use(): int { await Invoke(Request { value = 1 }) }\n");
            var discard = new SourceFile(Path.Combine(directory, "discard.ds"), common +
                "async fn use(): Unit { let pending = Dispatch<Worker>(Request { value = 1 })\n () }\n");
            var valid = new SourceFile(Path.Combine(directory, "valid.ds"), common +
                "async fn use(): int { await Invoke<Worker>(Request { value = 1 }) }\n");
            foreach (var file in new[] { unknown, mismatch, targetless, discard, valid })
                await File.WriteAllTextAsync(file.Path, file.Text);

            await AssertFailure(cli, directory, [unknown], unknown, "Missing", "Missing", "DS2047", "visible actor target");
            await AssertFailure(cli, directory, [mismatch], mismatch, "1)", "1", "DS2047", "message type Request");
            await AssertFailure(cli, directory, [targetless], targetless, "Invoke(Request", "Invoke", "DS2047", "one explicit target and one message");
            await AssertFailure(cli, directory, [discard], discard, "Dispatch<Worker>", "Dispatch", "DS2048", "directly awaited scoped entry");

            var accepted = DSharpCompiler.Compile(valid.Text, valid.Path);
            Assert.NotNull(accepted.CSharp);
            Assert.Empty(accepted.Diagnostics);
            var checkedControl = await Run(cli, directory, "check", valid.Path);
            Assert.Equal(0, checkedControl.ExitCode);
            Assert.Equal("", checkedControl.Stdout);
            Assert.Equal("", checkedControl.Stderr);
            var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
            Assert.True(File.Exists(runtime), $"Built runtime ABI missing: {runtime}");
            var output = Path.Combine(directory, "valid-output");
            var compiledControl = await RunWithRuntime(cli, directory, runtime, "compile", valid.Path, output);
            Assert.Equal(0, compiledControl.ExitCode);
            Assert.True(File.Exists(Path.Combine(output, "DSharp.Runtime.dll")));
            Assert.Contains("DSharp.Runtime", await File.ReadAllTextAsync(Path.Combine(output, "Generated.csproj")));

        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static async Task AssertFailure(string cli, string directory, SourceFile[] files, SourceFile invalid,
        string marker, string token, string code, string messagePart)
    {
        var result = files.Length == 1
            ? DSharpCompiler.Compile(files[0].Text, files[0].Path)
            : DSharpCompiler.Compile(files);
        Assert.Null(result.CSharp);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(code, diagnostic.Code);
        Assert.Equal(invalid.Path, diagnostic.Path);
        Assert.Contains(messagePart, diagnostic.Message);
        Assert.Equal(invalid.Text.IndexOf(marker, StringComparison.Ordinal), diagnostic.Span.Start);
        Assert.Equal(token, invalid.Text.Substring(diagnostic.Span.Start, diagnostic.Span.Length));
        var expected = $"{diagnostic.Path}({diagnostic.Span.Line},{diagnostic.Span.Column}): {diagnostic.Code}: {diagnostic.Message}{Environment.NewLine}";

        var paths = files.Select(file => file.Path).ToArray();
        var check = await Run(cli, directory, ["check", .. paths]);
        Assert.Equal(1, check.ExitCode);
        Assert.Equal("", check.Stdout);
        Assert.Equal(expected, check.Stderr);

        var output = Path.Combine(directory, $"out-{Guid.NewGuid():N}");
        var compile = await Run(cli, directory, ["compile", .. paths, output]);
        Assert.Equal(1, compile.ExitCode);
        Assert.Equal("", compile.Stdout);
        Assert.Equal(expected, compile.Stderr);
        Assert.False(Directory.Exists(output), "A diagnostic must prevent generated output creation.");
    }

    private static string RepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "DSharp.slnx"))) current = current.Parent;
        return current?.FullName ?? throw new InvalidOperationException("Repository root was not found.");
    }

    private static Task<(int ExitCode, string Stdout, string Stderr)> Run(string cli, string directory, params string[] arguments) => RunWithRuntime(cli, directory, null, arguments);

    private static async Task<(int ExitCode, string Stdout, string Stderr)> RunWithRuntime(string cli, string directory, string? runtime, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment.Remove("DSHARP_RUNTIME_ASSEMBLY");
        if (runtime is not null) start.Environment["DSHARP_RUNTIME_ASSEMBLY"] = runtime;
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
