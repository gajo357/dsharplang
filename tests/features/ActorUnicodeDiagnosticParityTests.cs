using System.Diagnostics;
using System.Text;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorUnicodeDiagnosticParityTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MultiFileQueueMismatchHasTheSameUtf16LocationInApiAndCli(bool reverse)
    {
        var root = RepositoryRoot();
        var cli = Path.Combine(root, "src/DSharp.Cli/bin/Release/net11.0/dsharp.dll");
        Assert.True(File.Exists(cli), $"Built CLI missing: {cli}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp actor diagnostics " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var contracts = new SourceFile(Path.Combine(directory, "contracts.ds"),
                "module Contracts\r\ntype Request { value: int }\r\n");
            var worker = new SourceFile(Path.Combine(directory, "worker.ds"),
                "module Workers\r\nimport Contracts\r\ntype Other { value: int }\r\n" +
                "actor Worker { helper(): string { \"😀\" } trigger Queue<Request>(\"q\") Handle(message: Other): int { 1 } }\r\n");
            var valid = new SourceFile(Path.Combine(directory, "valid worker.ds"),
                "module Workers\r\nimport Contracts\r\n" +
                "actor Worker { helper(): string { \"😀\" } trigger Queue<Request>(\"q\") Handle(message: Request): int { message.value } }\r\n");
            foreach (var file in new[] { contracts, worker, valid })
                await File.WriteAllTextAsync(file.Path, file.Text);

            SourceFile[] files = reverse ? [worker, contracts] : [contracts, worker];
            var result = DSharpCompiler.Compile(files);
            Assert.Null(result.CSharp);
            var diagnostic = Assert.Single(result.Diagnostics);
            Assert.Equal("DS2043", diagnostic.Code);
            Assert.Equal(worker.Path, diagnostic.Path);
            var start = worker.Text.IndexOf("Request>(\"q\")", StringComparison.Ordinal);
            var lineStart = worker.Text.LastIndexOf('\n', start) + 1;
            var prefix = worker.Text[lineStart..start];
            Assert.Equal(prefix.EnumerateRunes().Count() + 2, prefix.Length + 1);
            Assert.Equal(new SourceSpan(start, "Request".Length, 4, 56), diagnostic.Span);
            Assert.Equal($"Queue input must match Handle. Expected Handle(Workers.Other): int declared at {worker.Path}(4,70).", diagnostic.Message);

            var expected = $"{worker.Path}(4,56): DS2043: {diagnostic.Message}{Environment.NewLine}";
            var paths = files.Select(file => file.Path).ToArray();
            var check = await Run(cli, directory, ["check", .. paths]);
            Assert.Equal(1, check.ExitCode);
            Assert.Equal("", check.Stdout);
            Assert.Equal(expected, check.Stderr);
            var output = Path.Combine(directory, "rejected output");
            var compile = await Run(cli, directory, ["compile", .. paths, output]);
            Assert.Equal(1, compile.ExitCode);
            Assert.Equal("", compile.Stdout);
            Assert.Equal(expected, compile.Stderr);
            Assert.False(Directory.Exists(output));

            SourceFile[] controls = reverse ? [valid, contracts] : [contracts, valid];
            var accepted = DSharpCompiler.Compile(controls);
            Assert.NotNull(accepted.CSharp);
            Assert.Empty(accepted.Diagnostics);
            var validCheck = await Run(cli, directory, ["check", .. controls.Select(file => file.Path)]);
            Assert.Equal(0, validCheck.ExitCode);
            Assert.Equal("", validCheck.Stdout);
            Assert.Equal("", validCheck.Stderr);
        }
        finally { Directory.Delete(directory, recursive: true); }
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
