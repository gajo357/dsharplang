using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class InterpolationUtf16Tests
{
    [Fact]
    public async Task SupplementaryTextAndDiagnosticsPreserveUtf16Positions()
    {
        const string source = """
            module Demo
            fn render(value: string): string { $"😀{{{value}}}:{$"🛰️{42}"}:é" }
            """;
        var compiled = DSharpCompiler.Compile(source, "supplementary.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0,
            $"Expected scalar interpolation to compile: {string.Join("; ", compiled.Diagnostics)}");
        await WithGenerated(compiled.CSharp!, type =>
        {
            var render = type.GetMethod("render", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!;
            var actual = Assert.IsType<string>(render.Invoke(null, ["𐐷"]));
            Assert.Equal("😀{𐐷}:🛰️42:é", actual);
            Assert.Equal("😀{𐐷}:🛰️42:é".Length, actual.Length);
        });

        const string single = "module Demo\r\nfn render(): string { $\"😀{missing}\" }\r\n";
        AssertMissing(DSharpCompiler.Compile(single, "single.ds"), single, "single.ds", 2);

        const string library = "module Library\r\nfn value(): int { 42 }\r\n";
        const string application = "module App\r\nimport Library\r\nfn render(): string { $\"😀{missing}\" }\r\n";
        SourceFile[] files = [new("lib.ds", library), new("app.ds", application)];
        AssertMissing(DSharpCompiler.Compile(files), application, "app.ds", 3);
    }

    private static void AssertMissing(Compilation result, string source, string path, int expectedLine)
    {
        Assert.Null(result.CSharp);
        var error = Assert.Single(result.Diagnostics);
        Assert.Equal("DS2007", error.Code);
        Assert.Equal(path, error.Path);
        var start = source.IndexOf("missing", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var lineStart = source.LastIndexOf('\n', start) + 1;
        var prefix = source[lineStart..start];
        var column = prefix.Length + 1;
        Assert.Equal(prefix.EnumerateRunes().Count() + 2, column); // one supplementary character occupies two UTF-16 units
        Assert.Equal(new SourceSpan(start, "missing".Length, expectedLine, column), error.Span);
    }

    private static async Task WithGenerated(string csharp, Action<Type> verify)
    {
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-interpolation-utf16-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), csharp);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in new[] { "build", "Generated.csproj", "--nologo", "--verbosity", "quiet" }) start.ArgumentList.Add(argument);
            using var build = Process.Start(start)!;
            var stdout = build.StandardOutput.ReadToEndAsync(); var stderr = build.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            try { await build.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { build.Kill(true); throw new TimeoutException("Generated interpolation build timed out."); }
            Assert.True(build.ExitCode == 0, await stdout + await stderr);
            var context = new AssemblyLoadContext("interpolation-utf16-" + Guid.NewGuid(), isCollectible: true);
            try
            {
                var assembly = context.LoadFromAssemblyPath(Path.Combine(directory, "bin/Debug/net11.0/Generated.dll"));
                verify(assembly.GetType("DSharp.Generated.Demo")!);
            }
            finally { context.Unload(); }
        }
        finally { Directory.Delete(directory, true); }
    }
}
