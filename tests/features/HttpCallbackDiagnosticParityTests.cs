using System.Diagnostics;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class HttpCallbackDiagnosticParityTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task CallbackDiagnosticsRetainTheirSourceAndHandleContract(bool missingImport, bool reverse)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var cli = Path.Combine(root.FullName, "src/DSharp.Cli/bin/Release/net11.0/dsharp.dll");
        Assert.True(File.Exists(cli), $"Built CLI missing: {cli}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-http-diagnostic-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var contracts = new SourceFile(Path.Combine(directory, "contracts.ds"),
                "module Contracts\ntype Request { value: int }\ntype Raw { value: int }\ntype Reply { code: int }\n" +
                "fn mapBinding(error: string): Reply { Reply { code = 400 } }\nfn mapValue(value: int): Reply { Reply { code = value } }\n");
            var binding = new SourceFile(Path.Combine(directory, "binding.ds"),
                "module Binding\nimport Contracts\nfn decode(raw: Raw): Result<Request, string> { Success(Request { value = raw.value }) }\n");
            var other = new SourceFile(Path.Combine(directory, "other.ds"), "module Other\ntype Request { value: int }\n");
            var imports = missingImport ? "import Contracts\n" : "import Contracts\nimport Binding\nimport Other\n";
            var input = missingImport ? "Request" : "Other.Request";
            var worker = new SourceFile(Path.Combine(directory, "worker.ds"),
                "module Workers\n" + imports + $"actor Worker {{ trigger Http<Reply>(Binding.decode, mapBinding, mapValue) Handle(message: {input}): int {{ message.value }} }}\n");
            var valid = new SourceFile(Path.Combine(directory, "valid.ds"),
                "module Workers\nimport Contracts\nimport Binding\nactor Worker { trigger Http<Reply>(Binding.decode, mapBinding, mapValue) Handle(message: Request): int { message.value } }\n");
            foreach (var file in new[] { contracts, binding, other, worker, valid }) await File.WriteAllTextAsync(file.Path, file.Text);

            SourceFile[] sources = [contracts, binding, other, worker];
            if (reverse) Array.Reverse(sources);
            var result = DSharpCompiler.Compile(sources);
            Assert.Null(result.CSharp);
            var diagnostic = Assert.Single(result.Diagnostics);
            Assert.Equal(missingImport ? "DS2032" : "DS2046", diagnostic.Code);
            Assert.Equal(worker.Path, diagnostic.Path);
            var start = worker.Text.IndexOf("Binding.decode", StringComparison.Ordinal);
            var lineStart = worker.Text.LastIndexOf('\n', start) + 1;
            var line = worker.Text[..start].Count(c => c == '\n') + 1;
            Assert.Equal(new SourceSpan(start, "Binding.decode".Length, line, start - lineStart + 1), diagnostic.Span);
            var handle = worker.Text.IndexOf("Handle(message", StringComparison.Ordinal);
            var handleColumn = handle - worker.Text.LastIndexOf('\n', handle);
            var explanation = missingImport
                ? "Module 'Binding' is not imported in this file."
                : "HTTP binder must return intrinsic Result<HandleInput, BindingError>.";
            Assert.Equal($"{explanation} Expected Handle({input}): int declared at {worker.Path}({line},{handleColumn}).", diagnostic.Message);
            var expected = $"{worker.Path}({line},{start - lineStart + 1}): {diagnostic.Code}: {diagnostic.Message}{Environment.NewLine}";
            var paths = sources.Select(file => file.Path).ToArray();
            Assert.Equal((1, "", expected), await Run(cli, directory, ["check", .. paths]));
            var output = Path.Combine(directory, "rejected");
            Assert.Equal((1, "", expected), await Run(cli, directory, ["compile", .. paths, output]));
            Assert.False(Directory.Exists(output));

            SourceFile[] controls = [contracts, binding, other, valid];
            if (reverse) Array.Reverse(controls);
            var accepted = DSharpCompiler.Compile(controls);
            Assert.NotNull(accepted.CSharp);
            Assert.Empty(accepted.Diagnostics);
            Assert.Equal((0, "", ""), await Run(cli, directory, ["check", .. controls.Select(file => file.Path)]));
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
