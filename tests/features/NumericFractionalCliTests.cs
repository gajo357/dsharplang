using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class NumericFractionalCliTests
{
    private static readonly (string Type, object Value)[] Sources = [
        ("sbyte", (sbyte)1), ("byte", (byte)1), ("short", (short)1),
        ("ushort", (ushort)1), ("int", 1), ("uint", 1U), ("long", 1L),
        ("ulong", 1UL), ("float32", 1f), ("float", 1d), ("decimal", 1m)
    ];
    private static readonly (string Method, string Type, object Value)[] Destinations = [
        ("toFloat32", "float32", 1f), ("toFloat", "float", 1d), ("toDecimal", "decimal", 1m)
    ];

    [Fact]
    public async Task CliCompilesAndRunsEveryApprovedSourceDestinationPair()
    {
        var directory = MakeDirectory();
        try
        {
            var cli = FindCli();
            var functions = from destination in Destinations
                            from source in Sources
                            select $"fn {destination.Method}_{source.Type}(value: {source.Type}): Result<{destination.Type}, ValueError> {{ Numeric.{destination.Method}(value) }}";
            var text = "module Demo\nimport Numeric\n" + string.Join("\n", functions) + "\n" + """
                fn literal32(): Result<float32, ValueError> { Numeric.toFloat32(1.5m) }
                fn literal64(): Result<float, ValueError> { Numeric.toFloat(1.5f) }
                fn literalDecimal(): Result<decimal, ValueError> { Numeric.toDecimal(1.5) }
                """;
            var path = Path.Combine(directory, "valid.ds");
            await File.WriteAllTextAsync(path, text);
            var api = DSharpCompiler.Compile(text, path);
            Assert.True(api.CSharp is not null && api.Diagnostics.Count == 0, string.Join("; ", api.Diagnostics));
            var checkedSource = await RunCli(cli, directory, "check", path);
            Assert.Equal(0, checkedSource.ExitCode);
            Assert.Equal("", checkedSource.Stdout);
            Assert.Equal("", checkedSource.Stderr);
            var output = Path.Combine(directory, "output");
            var compiled = await RunCli(cli, directory, "compile", path, output);
            Assert.True(compiled.ExitCode == 0, compiled.Stdout + compiled.Stderr);
            Assert.Equal(api.CSharp, await File.ReadAllTextAsync(Path.Combine(output, "Generated.cs")));
            var context = new AssemblyLoadContext("fractional-cli-" + Guid.NewGuid(), isCollectible: true);
            try
            {
                var assembly = context.LoadFromAssemblyPath(Path.Combine(output, "bin", "Debug", "net11.0", "Generated.dll"));
                var module = assembly.GetType("DSharp.Generated.Demo")!;
                foreach (var destination in Destinations)
                foreach (var source in Sources)
                {
                    var method = module.GetMethod(destination.Method + "_" + source.Type, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
                    var result = method.Invoke(null, [source.Value])!;
                    Assert.Equal(0, Tag(result));
                    var value = result.GetType().GetProperty("__dsharp_case_0_item_0", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(result);
                    Assert.Equal(destination.Value, value);
                }
                foreach (var (name, expected) in new (string, object)[] { ("literal32", 1.5f), ("literal64", 1.5d), ("literalDecimal", 1.5m) })
                {
                    var result = module.GetMethod(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null)!;
                    Assert.Equal(0, Tag(result));
                    Assert.Equal(expected, result.GetType().GetProperty("__dsharp_case_0_item_0", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(result));
                }
            }
            finally { context.Unload(); }
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task CliAndApiRejectTheSameInvalidFractionalCalls()
    {
        var directory = MakeDirectory();
        try
        {
            var cli = FindCli();
            foreach (var destination in Destinations)
            foreach (var input in new[] { "true", "", "1, 2" })
                await CheckInvalid(cli, directory, $"module Demo\nimport Numeric\nfn run(): Result<{destination.Type}, ValueError> {{ Numeric.{destination.Method}({input}) }}");
            foreach (var destination in Destinations)
                await CheckInvalid(cli, directory, $"module Demo\nfn run(): Result<{destination.Type}, ValueError> {{ Numeric.{destination.Method}(1) }}");
            foreach (var destination in Destinations)
                await CheckInvalid(cli, directory, $"module Demo\nimport Numeric\nfn run(): Result<{destination.Type}, ValueError> {{ Numeric.{destination.Method}<int>(1) }}");
        }
        finally { Directory.Delete(directory, true); }
    }

    private static async Task CheckInvalid(string cli, string directory, string source)
    {
        var path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".ds");
        await File.WriteAllTextAsync(path, source);
        var api = DSharpCompiler.Compile(source, path);
        Assert.Null(api.CSharp);
        var diagnostic = Assert.Single(api.Diagnostics);
        var expected = $"{diagnostic.Path}({diagnostic.Span.Line},{diagnostic.Span.Column}): {diagnostic.Code}: {diagnostic.Message}{Environment.NewLine}";
        var check = await RunCli(cli, directory, "check", path);
        Assert.Equal(1, check.ExitCode);
        Assert.Equal("", check.Stdout);
        Assert.Equal(expected, check.Stderr);
        var output = Path.Combine(directory, Guid.NewGuid().ToString("N"));
        var compile = await RunCli(cli, directory, "compile", path, output);
        Assert.Equal(1, compile.ExitCode);
        Assert.Equal("", compile.Stdout);
        Assert.Equal(expected, compile.Stderr);
        Assert.False(Directory.Exists(output));
    }

    private static string MakeDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-fractional-cli-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
        return directory;
    }
    private static string FindCli()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "DSharp.slnx"))) current = current.Parent;
        Assert.NotNull(current);
        var cli = Path.Combine(current.FullName, "src/DSharp.Cli/bin/Release/net11.0/dsharp.dll");
        Assert.True(File.Exists(cli), $"Built CLI missing: {cli}");
        return cli;
    }
    private static int Tag(object value) => (int)value.GetType().GetProperty("__dsharp_tag", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(value)!;
    private static async Task<(int ExitCode, string Stdout, string Stderr)> RunCli(string cli, string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment.Remove("DSHARP_RUNTIME_ASSEMBLY");
        start.ArgumentList.Add(cli);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Fractional conversion CLI check timed out."); }
        return (process.ExitCode, await stdout, await stderr);
    }
}
