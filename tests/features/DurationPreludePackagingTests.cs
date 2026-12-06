using System.Diagnostics;
using System.Security.Cryptography;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class DurationPreludePackagingTests
{
    [Fact]
    public async Task EmbeddedSetupMarkerIsExtractedAndExecutedOutsideCheckout()
    {
        var root = RepositoryRoot();
        var source = await File.ReadAllBytesAsync(Path.Combine(root, "src/DSharp.Compiler/Prelude/Duration.ds"));
        var expected = Convert.ToHexString(SHA256.HashData(source));
        var compiler = typeof(DSharpCompiler).Assembly.Location;
        var cliDirectory = Path.Combine(root, "src/DSharp.Cli/bin/Release/net11.0");
        var cliCompiler = Path.Combine(cliDirectory, "DSharp.Compiler.dll");
        var cli = Path.Combine(cliDirectory, "dsharp.dll");
        Assert.True(File.Exists(compiler) && File.Exists(cliCompiler) && File.Exists(cli), "Compiler and CLI artifacts must be built.");
        var directory = Path.Combine(Path.GetTempPath(), "duration-resource-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            await File.WriteAllTextAsync(Path.Combine(directory, "Probe.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), """
                using System.Reflection;
                using System.Security.Cryptography;
                var assembly = Assembly.LoadFrom(args[0]);
                if (args[1] == "resource") {
                    using var input = assembly.GetManifestResourceStream("DSharp.Compiler.Prelude.Duration.ds") ?? throw new Exception("Resource missing");
                    using var copy = new MemoryStream(); input.CopyTo(copy);
                    var bytes = copy.ToArray(); File.WriteAllBytes(args[2], bytes);
                    Console.WriteLine(Convert.ToHexString(SHA256.HashData(bytes)));
                } else {
                    var method = assembly.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)).Single(m => m.Name == "marker");
                    Console.WriteLine(method.Invoke(null, null));
                }
                """);
            await RequireSuccess(directory, "build", "Probe.csproj", "-c", "Release", "--nologo");
            var probe = Path.Combine(directory, "bin/Release/net11.0/Probe.dll");
            var extracted = Path.Combine(directory, "marker.ds");
            foreach (var artifact in new[] { compiler, cliCompiler })
            {
                var result = await RequireSuccess(directory, probe, artifact, "resource", extracted);
                Assert.Equal(expected, result.Trim());
                Assert.Equal(source, await File.ReadAllBytesAsync(extracted));
            }
            var compiled = DSharpCompiler.Compile(await File.ReadAllTextAsync(extracted), "marker.ds");
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
            await RequireSuccess(directory, cli, "check", extracted);
            var output = Path.Combine(directory, "generated");
            await RequireSuccess(directory, cli, "compile", extracted, output);
            var answer = await RequireSuccess(directory, probe, Path.Combine(output, "bin/Debug/net11.0/Generated.dll"), "execute");
            Assert.Equal("17", answer.Trim());
        }
        finally { Directory.Delete(directory, true); }
    }

    private static string RepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "DSharp.slnx"))) current = current.Parent;
        return current?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
    private static async Task<string> RequireSuccess(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Duration packaging probe timed out."); }
        var output = await stdout; var error = await stderr;
        Assert.True(process.ExitCode == 0, $"dotnet {string.Join(' ', arguments)} failed: {output}\n{error}");
        return output;
    }
}
