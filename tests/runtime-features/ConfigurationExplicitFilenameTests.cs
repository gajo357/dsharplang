using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationExplicitFilenameTests
{
    private static readonly JsonScalarRecordSchema Settings = new([new("port", JsonRecordFieldKind.Integer)]);
    private static readonly byte[] Defaults = """{"port":80}"""u8.ToArray();
    private static readonly ConfigurationEnvironmentBinding Port = new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);

    [Fact]
    public void TrailingSeparatorIsInvalidBeforeProcessAndDomainCallbacks()
    {
        WithFixture(directory =>
        {
            var file = Path.Combine(directory.FullName, "private-base.json");
            File.WriteAllText(file, """{"port":81}""");
            var filename = file + Path.DirectorySeparatorChar;
            var processReads = 0;
            var domainCalls = 0;
            foreach (var required in new[] { false, true })
            {
                var registration = new ConfigurationRegistration(Settings, [new("active", null)], [Port],
                    new(filename, required, MaximumBytes: 128), Defaults, _ => { domainCalls++; return null; });
                var result = registration.ResolveProcess("active", _ => { processReads++; return "89"; });

                Assert.Equal(new(ConfigurationLayer.BaseJson, ConfigurationFileProblem.InvalidPath, null), result.Error);
                Assert.Null(result.Snapshot);
                Assert.DoesNotContain("private-base", result.Error.ToString());
            }
            Assert.Equal(0, processReads);
            Assert.Equal(0, domainCalls);
        });
    }

    [Fact]
    public void TerminalDotDoesNotSelectTheExistingProfileFile()
    {
        WithFixture(directory =>
        {
            var file = Path.Combine(directory.FullName, "private-profile.json");
            File.WriteAllText(file, """{"port":81}""");
            var selected = new ConfigurationJsonFile(Path.Combine(file, "."), Required: false);
            var registration = new ConfigurationRegistration(Settings, [new("active", selected)], [], defaults: Defaults);
            var result = registration.ResolveCaptured("active", []);

            Assert.Equal(new(ConfigurationLayer.EnvironmentJson, ConfigurationFileProblem.InvalidPath, null), result.Error);
            Assert.Null(result.Snapshot);
            Assert.DoesNotContain("private-profile", result.Error.ToString());
        });
    }

    [Fact]
    public void TerminalParentSegmentIsRejectedBeforeTheMissingRequiredBaseFile()
    {
        WithFixture(directory =>
        {
            var baseFile = new ConfigurationJsonFile(Path.Combine(directory.FullName, "missing-base.json"), Required: true);
            var child = directory.CreateSubdirectory("private-folder");
            var selected = new ConfigurationJsonFile(Path.Combine(child.FullName, ".."), Required: true);
            var registration = new ConfigurationRegistration(Settings, [new("active", selected)], [], baseFile, Defaults);
            var result = registration.ResolveCaptured("active", []);

            Assert.Equal(new(ConfigurationLayer.EnvironmentJson, ConfigurationFileProblem.InvalidPath, null), result.Error);
            Assert.Null(result.Snapshot);
            Assert.DoesNotContain("private-folder", result.Error.ToString());
        });
    }

    [Fact]
    public void IntermediateNavigationAndARealMissingOptionalFileRemainValid()
    {
        WithFixture(directory =>
        {
            var child = directory.CreateSubdirectory("section");
            var file = Path.Combine(directory.FullName, "settings..json");
            File.WriteAllText(file, """{"port":83}""");
            var missing = new ConfigurationJsonFile(Path.Combine(directory.FullName, "absent", "base.json"), Required: false);
            var selected = new ConfigurationJsonFile(Path.Combine(child.FullName, ".", "..", "settings..json"), Required: true);
            var registration = new ConfigurationRegistration(Settings, [new("active", selected)], [], missing, Defaults);
            var result = registration.ResolveCaptured("active", []);

            Assert.Null(result.Error);
            Assert.Equal(83, Assert.IsType<JsonScalarRecord>(result.Snapshot).ValueAt(0));
        });
    }

    private static void WithFixture(Action<DirectoryInfo> check)
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-explicit-filename-");
        try { check(directory); }
        finally { directory.Delete(recursive: true); }
    }
}
