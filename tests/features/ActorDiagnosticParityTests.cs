using System.Diagnostics;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorDiagnosticParityTests
{
    [Fact]
    public async Task ExistingActorDiagnosticsMatchTheCliAndPreventOutput()
    {
        var root = RepositoryRoot();
        var cli = Path.Combine(root, "src/DSharp.Cli/bin/Release/net11.0/dsharp.dll");
        Assert.True(File.Exists(cli), $"Built CLI missing: {cli}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-actor-diagnostics-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var missing = new SourceFile(Path.Combine(directory, "missing.ds"),
                "module Demo\ntype Request { value: int }\nactor Worker { helper(value: int): int { value } }\n");
            var mismatch = new SourceFile(Path.Combine(directory, "mismatch.ds"),
                "module Demo\ntype Request { value: int }\ntype Other { value: int }\nactor Worker { trigger Queue<Request>(\"q\") Handle(message: Other): int { 1 } }\n");
            var unknown = new SourceFile(Path.Combine(directory, "unknown.ds"),
                "module Demo\ntype Request { value: int }\nactor Worker { Handle(message: Request): int { message.value } }\nasync fn use() { await Dispatch<Missing>(Request { value = 1 }) }\n");
            var contracts = new SourceFile(Path.Combine(directory, "contracts.ds"),
                "module Contracts\ntype Request { value: int }\n");
            var worker = new SourceFile(Path.Combine(directory, "worker.ds"),
                "module Workers\nimport Contracts\ntype Other { value: int }\nactor Worker { trigger Queue<Request>(\"q\") Handle(message: Other): int { 1 } }\n");
            var valid = new SourceFile(Path.Combine(directory, "valid.ds"),
                "module Demo\ntype Request { value: int }\nactor Worker { trigger Queue<Request>(\"q\") Handle(message: Request): int { message.value } }\n");

            foreach (var file in new[] { missing, mismatch, unknown, contracts, worker, valid })
                await File.WriteAllTextAsync(file.Path, file.Text);

            await AssertFailure(cli, directory, [missing], missing, "Worker", "Worker", "DS2042", "exactly one Handle");
            await AssertFailure(cli, directory, [mismatch], mismatch, "Request>(\"q\")", "Request", "DS2043", "Expected Handle(Other): int declared at");
            await AssertFailure(cli, directory, [unknown], unknown, "Missing", "Missing", "DS2048", "visible actor target");
            await AssertFailure(cli, directory, [contracts, worker], worker, "Request>(\"q\")", "Request", "DS2043", "Expected Handle(Workers.Other): int declared at");

            var accepted = DSharpCompiler.Compile(valid.Text, valid.Path);
            Assert.NotNull(accepted.CSharp);
            Assert.Empty(accepted.Diagnostics);
            var checkedControl = await Run(cli, directory, "check", valid.Path);
            Assert.Equal(0, checkedControl.ExitCode);
            Assert.Equal("", checkedControl.Stdout);
            Assert.Equal("", checkedControl.Stderr);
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
        if (code == "DS2043")
        {
            var handleStart = invalid.Text.IndexOf("Handle(message", StringComparison.Ordinal);
            Assert.True(handleStart >= 0);
            var lineStart = invalid.Text.LastIndexOf('\n', handleStart) + 1;
            var line = invalid.Text[..handleStart].Count(character => character == '\n') + 1;
            var column = handleStart - lineStart + 1;
            Assert.Contains($"declared at {invalid.Path}({line},{column}).", diagnostic.Message);
        }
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
