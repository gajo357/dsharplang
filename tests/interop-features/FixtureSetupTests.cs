using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using Xunit;

namespace DSharp.Interop.Tests;

public sealed class FixtureSetupTests
{
    private static string EvidenceFile(string name) =>
        Path.Combine(Environment.GetEnvironmentVariable("DSHARP_INTEROP_EVIDENCE")
            ?? throw new InvalidOperationException("Run this suite through the interop verifier."), name);

    [Fact]
    public void TwoIndependentPackedFixturesMatchTheReviewedDigest()
    {
        var expected = File.ReadAllText(EvidenceFile("expected.sha256")).Trim();
        var hashes = File.ReadAllLines(EvidenceFile("hashes"));
        Assert.Matches("^[a-f0-9]{64}$", expected);
        Assert.Equal(new[] { expected, expected }, hashes);
    }

    [Fact]
    public void TwoLockedLocalRestoresRunTheManagedProbe()
    {
        Assert.Equal(new[] { "42", "42" }, File.ReadAllLines(EvidenceFile("outputs")));
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            using var lockFile = JsonDocument.Parse(File.ReadAllBytes(EvidenceFile($"lock-{attempt}.json")));
            var dependencies = lockFile.RootElement.GetProperty("dependencies").GetProperty("net11.0");
            var fixture = Assert.Single(dependencies.EnumerateObject());
            Assert.Equal("DSharp.ManagedProbe", fixture.Name);
            Assert.Equal("Direct", fixture.Value.GetProperty("type").GetString());
            Assert.Equal("[1.0.0, 1.0.0]", fixture.Value.GetProperty("requested").GetString());
            Assert.Equal("1.0.0", fixture.Value.GetProperty("resolved").GetString());
            Assert.NotEmpty(fixture.Value.GetProperty("contentHash").GetString()!);
        }
    }

    [Fact]
    public void FixtureHasOnlyTheExpectedManagedAsset()
    {
        using var archive = ZipFile.OpenRead(EvidenceFile("DSharp.ManagedProbe.1.0.0.nupkg"));
        Assert.Equal(new[]
        {
            "DSharp.ManagedProbe.nuspec",
            "[Content_Types].xml",
            "_rels/.rels",
            "lib/net11.0/ManagedProbe.dll",
            "package/services/metadata/core-properties/nuget.psmdcp",
        }, archive.Entries.Select(entry => entry.FullName));
        Assert.DoesNotContain(typeof(FixtureSetupTests).Assembly.GetReferencedAssemblies(),
            (AssemblyName name) => name.Name == "ManagedProbe");
    }

    [Fact]
    public async Task InspectorRejectsChangedDigestAndAnUnexpectedReadme()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-interop-inspection-");
        try
        {
            var changedDigest = Path.Combine(directory.FullName, "changed.sha256");
            File.WriteAllText(changedDigest, new string('0', 64) + "\n");
            var package = EvidenceFile("DSharp.ManagedProbe.1.0.0.nupkg");
            await AssertInspectorRejects("inspect", package, changedDigest,
                "The managed fixture digest does not match the reviewed pin.");

            var withReadme = Path.Combine(directory.FullName, "fixture-with-readme.nupkg");
            File.Copy(package, withReadme);
            using (var archive = ZipFile.Open(withReadme, ZipArchiveMode.Update))
            using (var writer = new StreamWriter(archive.CreateEntry("readme.txt").Open()))
                writer.WriteLine("An ordinary, unexpected package file.");

            var rejected = Path.Combine(directory.FullName, "rejected.nupkg");
            await AssertInspectorRejects("normalize", withReadme, rejected, "Unexpected package entry count.");
            Assert.False(File.Exists(rejected));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task AssertInspectorRejects(string operation, string input, string output, string message)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardError = true };
        start.ArgumentList.Add(EvidenceFile("inspector/Inspector.dll"));
        start.ArgumentList.Add(operation);
        start.ArgumentList.Add(input);
        start.ArgumentList.Add(output);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Inspector did not start.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            Assert.Equal(1, process.ExitCode);
            Assert.Contains(message, await error, StringComparison.Ordinal);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
    }
}
