using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationFileParentTests
{
    private static readonly JsonScalarRecordSchema Settings = new([new("port", JsonRecordFieldKind.Integer)]);
    private static readonly byte[] Defaults = """{"port":80}"""u8.ToArray();
    private static readonly ConfigurationEnvironmentBinding Port = new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);

    [Fact]
    public void OptionalBaseBelowExistingFileStopsLaterSources()
    {
        WithFixture(directory =>
        {
            var parent = Path.Combine(directory.FullName, "private-parent");
            File.WriteAllText(parent, "{}");
            var selected = Path.Combine(directory.FullName, "profile.json");
            File.WriteAllText(selected, """{"port":81}""");
            var baseFile = new ConfigurationJsonFile(Path.Combine(parent, "base.json"), Required: false, MaximumBytes: 128);
            var processReads = 0;
            var domainCalls = 0;
            var registration = new ConfigurationRegistration(Settings, [new("active", new(selected, true))], [Port],
                baseFile, Defaults, _ => { domainCalls++; return null; });

            var result = registration.ResolveProcess("active", _ => { processReads++; return "89"; });

            Assert.Equal(new(ConfigurationLayer.BaseJson, ConfigurationFileProblem.InvalidPath, null), result.Error);
            Assert.Null(result.Snapshot);
            Assert.DoesNotContain("private-parent", result.Error.ToString());
            Assert.Equal(0, processReads);
            Assert.Equal(0, domainCalls);
        });
    }

    [Fact]
    public void SelectedPathCanRecoverAfterReplacingItsObstructingParentWithADirectory()
    {
        WithFixture(directory =>
        {
            var parent = Path.Combine(directory.FullName, "private-parent");
            File.WriteAllText(parent, "{}");
            var file = Path.Combine(parent, "child", "profile.json");
            var registrations = new[] { false, true }.Select(required => new ConfigurationRegistration(Settings,
                [new("active", new(file, required))], [], defaults: Defaults)).ToArray();

            foreach (var registration in registrations)
            {
                var result = registration.ResolveCaptured("active", []);
                Assert.Equal(new(ConfigurationLayer.EnvironmentJson, ConfigurationFileProblem.InvalidPath, null), result.Error);
                Assert.Null(result.Snapshot);
                Assert.DoesNotContain("private-parent", result.Error.ToString());
            }

            File.Delete(parent);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, """{"port":83}""");
            foreach (var registration in registrations)
            {
                var result = registration.ResolveCaptured("active", []);
                Assert.Null(result.Error);
                Assert.Equal(83, Assert.IsType<JsonScalarRecord>(result.Snapshot).ValueAt(0));
            }
        });
    }

    [Fact]
    public void NormalizedPathsWithGenuinelyMissingDirectoriesKeepOptionalAndRequiredBehavior()
    {
        WithFixture(directory =>
        {
            var adjacent = Path.Combine(directory.FullName, "adjacent-file");
            File.WriteAllText(adjacent, "{}");
            var path = Path.Combine(adjacent, "..", "absent", "base.json");

            var optional = ConfigurationFileResolver.Resolve(Settings, new(path, Required: false), defaults: Defaults);
            Assert.Null(optional.Error);
            Assert.Equal(80, Assert.IsType<JsonScalarRecord>(optional.Snapshot).ValueAt(0));

            var required = ConfigurationFileResolver.Resolve(Settings, new(path, Required: true), defaults: Defaults);
            Assert.Equal(new(ConfigurationLayer.BaseJson, ConfigurationFileProblem.Missing, null), required.Error);
            Assert.Null(required.Snapshot);
        });
    }

    [Fact]
    public void LinuxDistinguishesLinksToFilesFromDirectoryLinksAndAbsentTargets()
    {
        if (!OperatingSystem.IsLinux()) return;

        WithFixture(directory =>
        {
            var file = Path.Combine(directory.FullName, "target-file");
            File.WriteAllText(file, "{}");
            var fileLink = Path.Combine(directory.FullName, "private-file-link");
            File.CreateSymbolicLink(fileLink, file);
            var validTarget = directory.CreateSubdirectory("target-directory");
            File.WriteAllText(Path.Combine(validTarget.FullName, "base.json"), """{"port":86}""");
            var directoryLink = Path.Combine(directory.FullName, "directory-link");
            Directory.CreateSymbolicLink(directoryLink, validTarget.FullName);
            var absentLink = Path.Combine(directory.FullName, "absent-link");
            Directory.CreateSymbolicLink(absentLink, Path.Combine(directory.FullName, "absent-target"));

            var invalid = ResolveBelow(fileLink);
            Assert.Equal(new(ConfigurationLayer.BaseJson, ConfigurationFileProblem.InvalidPath, null), invalid.Error);
            Assert.Null(invalid.Snapshot);
            Assert.DoesNotContain("private-file-link", invalid.Error.ToString());

            var existing = ResolveBelow(directoryLink);
            Assert.Null(existing.Error);
            Assert.Equal(86, Assert.IsType<JsonScalarRecord>(existing.Snapshot).ValueAt(0));

            var absent = ResolveBelow(absentLink);
            Assert.Null(absent.Error);
            Assert.Equal(80, Assert.IsType<JsonScalarRecord>(absent.Snapshot).ValueAt(0));

            (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) ResolveBelow(string parent) =>
                ConfigurationFileResolver.Resolve(Settings, new(Path.Combine(parent, "base.json"), Required: false), defaults: Defaults);
        });
    }

    private static void WithFixture(Action<DirectoryInfo> check)
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-file-parent-");
        try { check(directory); }
        finally { directory.Delete(recursive: true); }
    }
}
