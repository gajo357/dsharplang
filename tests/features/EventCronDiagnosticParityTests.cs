using System.Diagnostics;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class EventCronDiagnosticParityTests
{
    [Theory]
    [InlineData("event-mismatch")]
    [InlineData("event-duplicate")]
    [InlineData("cron-mismatch")]
    [InlineData("cron-duplicate")]
    public async Task CrossFileTriggerErrorsMatchApiAndCliInBothSourceOrders(string scenario)
    {
        var (member, marker, token, code, explanation) = scenario switch
        {
            "event-mismatch" => ("trigger Event<Other>()", "Other>()", "Other", "DS2044", "Event input must match Handle."),
            "event-duplicate" => ("trigger Event<Request>() trigger Event<Request>()", "Request>() Handle", "Request", "DS2044", "An event message contract cannot be duplicated within an actor."),
            "cron-mismatch" => ("trigger Cron<Other>(\"job\", \"x\")", "Other>(\"job\"", "Other", "DS2045", "Cron input must match Handle."),
            "cron-duplicate" => ("trigger Cron<Request>(\"job\", \"x\") trigger Cron<Request>(\"job\", \"y\")", "\"job\", \"y\"", "\"job\"", "DS2045", "Cron names must be nonempty and unique within an actor."),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario))
        };
        var cli = Path.Combine(RepositoryRoot(), "src/DSharp.Cli/bin/Release/net11.0/dsharp.dll");
        Assert.True(File.Exists(cli), $"Built CLI missing: {cli}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp event cron parity " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var contracts = new SourceFile(Path.Combine(directory, "contracts.ds"),
                "module Contracts\r\ntype Request { value: int }\r\ntype Other { value: int }\r\n");
            var worker = new SourceFile(Path.Combine(directory, "invalid worker.ds"),
                "module Workers\r\nimport Contracts\r\n" +
                $"actor Worker {{ helper(): string {{ \"😀\" }} {member} Handle(message: Request): int {{ message.value }} }}\r\n");
            var valid = new SourceFile(Path.Combine(directory, "valid worker.ds"),
                "module Workers\r\nimport Contracts\r\n" +
                "actor Worker { helper(): string { \"😀\" } trigger Event<Request>() trigger Cron<Request>(\"job\", \"x\") Handle(message: Request): int { message.value } }\r\n");
            foreach (var file in new[] { contracts, worker, valid })
                await File.WriteAllTextAsync(file.Path, file.Text);

            var start = worker.Text.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(start >= 0, $"Marker missing: {marker}");
            var lineStart = worker.Text.LastIndexOf('\n', start) + 1;
            var column = start - lineStart + 1;
            var handle = worker.Text.IndexOf("Handle(message", StringComparison.Ordinal);
            var handleColumn = handle - lineStart + 1;
            var message = $"{explanation} Expected Handle(Contracts.Request): int declared at {worker.Path}(3,{handleColumn}).";
            var expected = $"{worker.Path}(3,{column}): {code}: {message}{Environment.NewLine}";

            foreach (var reverse in new[] { false, true })
            {
                SourceFile[] sources = reverse ? [worker, contracts] : [contracts, worker];
                var result = DSharpCompiler.Compile(sources);
                Assert.Null(result.CSharp);
                var diagnostic = Assert.Single(result.Diagnostics);
                Assert.Equal(code, diagnostic.Code);
                Assert.Equal(worker.Path, diagnostic.Path);
                Assert.Equal(new SourceSpan(start, token.Length, 3, column), diagnostic.Span);
                Assert.Equal(token, worker.Text.Substring(diagnostic.Span.Start, diagnostic.Span.Length));
                Assert.Equal(message, diagnostic.Message);

                var paths = sources.Select(file => file.Path).ToArray();
                var check = await Run(cli, directory, ["check", .. paths]);
                Assert.Equal(1, check.ExitCode);
                Assert.Equal("", check.Stdout);
                Assert.Equal(expected, check.Stderr);
                var output = Path.Combine(directory, reverse ? "rejected reverse" : "rejected forward");
                var compile = await Run(cli, directory, ["compile", .. paths, output]);
                Assert.Equal(1, compile.ExitCode);
                Assert.Equal("", compile.Stdout);
                Assert.Equal(expected, compile.Stderr);
                Assert.False(Directory.Exists(output));

                SourceFile[] controls = reverse ? [valid, contracts] : [contracts, valid];
                var accepted = DSharpCompiler.Compile(controls);
                Assert.NotNull(accepted.CSharp);
                Assert.Empty(accepted.Diagnostics);
                var actor = Assert.Single(accepted.Actors);
                Assert.Single(actor.EventBindings);
                Assert.Single(actor.CronBindings);
                var validCheck = await Run(cli, directory, ["check", .. controls.Select(file => file.Path)]);
                Assert.Equal(0, validCheck.ExitCode);
                Assert.Equal("", validCheck.Stdout);
                Assert.Equal("", validCheck.Stderr);
            }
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
