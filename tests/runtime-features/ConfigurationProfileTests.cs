using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationProfileTests
{
    private static readonly JsonScalarRecordSchema Settings = new(
    [
        new("port", JsonRecordFieldKind.Integer),
        new("theme", JsonRecordFieldKind.String),
        new("region", JsonRecordFieldKind.String)
    ]);
    private static readonly byte[] Defaults = """{"port":80,"theme":"default","region":"default"}"""u8.ToArray();
    private static readonly ConfigurationEnvironmentBinding Port = new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);

    [Fact]
    public void SelectedProfileUsesOnlyItsRegisteredFileAndKeepsTypedPrecedence()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-configuration-profile-");
        try
        {
            var basePath = Path.Combine(directory.FullName, "base.json");
            var selectedPath = Path.Combine(directory.FullName, "explicit-settings.json");
            var unusedPath = Path.Combine(directory.FullName, "different-settings.json");
            File.WriteAllText(basePath, """{"port":81,"region":"base-region"}""");
            File.WriteAllText(selectedPath, """{"port":82,"theme":"selected-theme"}""");
            File.WriteAllText(unusedPath, "{private-fixture-invalid");
            ConfigurationFileProfile[] profiles = [new("other", new(unusedPath, true)), new("selected", new(selectedPath, true))];
            var baseFile = new ConfigurationJsonFile(basePath, true);
            var keys = new List<string>();
            var validated = 0;

            ConfigurationDomainRejection? Check(JsonScalarRecord snapshot)
            {
                validated++;
                return (int)snapshot.ValueAt(0)! >= 80 ? null : new(0);
            }

            var accepted = ConfigurationProfileResolver.ResolveProcess(Settings, "selected", profiles, [Port], baseFile,
                Defaults, validateDomain: Check, readVariable: key => { keys.Add(key); return "83"; });

            Assert.Null(accepted.Error);
            var snapshot = Assert.IsType<JsonScalarRecord>(accepted.Snapshot);
            Assert.Equal(83, snapshot.ValueAt(0));
            Assert.Equal("selected-theme", snapshot.ValueAt(1));
            Assert.Equal("base-region", snapshot.ValueAt(2));
            Assert.Equal("APP_PORT", Assert.Single(keys));
            Assert.Equal(1, validated);

            var rejected = ConfigurationProfileResolver.ResolveProcess(Settings, "selected", profiles, [Port], baseFile,
                Defaults, validateDomain: Check, readVariable: _ => "42");
            Assert.Null(rejected.Snapshot);
            Assert.Equal(new(null, null, null, DomainError: new(ConfigurationDomainProblem.Rejected, "$[\"port\"]")),
                rejected.Error);
            Assert.Equal(2, validated);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void InvalidSelectionAndDeclarationsFailBeforeReadingAnySource()
    {
        var known = new ConfigurationFileProfile("private-selected-fixture", null);
        var other = new ConfigurationFileProfile("private-other-fixture", null);
        (string? Name, ConfigurationFileProfile[] Profiles, ConfigurationProfileProblem Error)[] cases =
        [
            (null, [known], ConfigurationProfileProblem.InvalidSelection),
            (" ", [known], ConfigurationProfileProblem.InvalidSelection),
            ("PRIVATE-SELECTED-FIXTURE", [known], ConfigurationProfileProblem.UnknownSelection),
            ("private-unregistered-fixture", [known], ConfigurationProfileProblem.UnknownSelection),
            (known.Name, [known, default], ConfigurationProfileProblem.InvalidDeclaration),
            (known.Name, [known, known], ConfigurationProfileProblem.DuplicateDeclaration),
            (known.Name, [known, other, other], ConfigurationProfileProblem.DuplicateDeclaration)
        ];
        var reads = 0;
        var validations = 0;
        foreach (var example in cases)
        {
            var result = ConfigurationProfileResolver.ResolveProcess(Settings, example.Name, example.Profiles, [Port],
                new("private-relative-fixture.json", true), Defaults,
                validateDomain: _ => { validations++; return null; }, readVariable: _ => { reads++; return "80"; });
            Assert.Null(result.Snapshot);
            Assert.Equal(new(ConfigurationLayer.EnvironmentJson, null, null, ProfileProblem: example.Error), result.Error);
        }
        Assert.Equal(0, reads);
        Assert.Equal(0, validations);
    }

    [Fact]
    public void AbsenceAndMalformedSelectedFilesFollowExistingSourceRules()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-configuration-profile-");
        try
        {
            var missing = Path.Combine(directory.FullName, "private-missing-fixture.json");
            var malformed = Path.Combine(directory.FullName, "private-malformed-fixture.json");
            File.WriteAllText(malformed, """{"port": "private-fixture-value", "theme": }""");

            ConfigurationFileProfile[] profiles =
            [
                new("no-file", null), new("optional", new(missing, false)),
                new("required", new(missing, true)), new("malformed", new(malformed, false))
            ];
            var omitted = ConfigurationProfileResolver.ResolveProcess(Settings, "no-file", profiles, [], defaults: Defaults);
            var absent = ConfigurationProfileResolver.ResolveProcess(Settings, "optional", profiles, [], defaults: Defaults);
            Assert.Null(omitted.Error);
            Assert.Null(absent.Error);
            Assert.Equal(80, Assert.IsType<JsonScalarRecord>(omitted.Snapshot).ValueAt(0));
            Assert.Equal(80, Assert.IsType<JsonScalarRecord>(absent.Snapshot).ValueAt(0));

            var required = ConfigurationProfileResolver.ResolveProcess(Settings, "required", profiles, [], defaults: Defaults);
            Assert.Null(required.Snapshot);
            Assert.Equal(new(ConfigurationLayer.EnvironmentJson, ConfigurationFileProblem.Missing, null), required.Error);

            var invalid = ConfigurationProfileResolver.ResolveProcess(Settings, "malformed", profiles, [], defaults: Defaults);
            Assert.Null(invalid.Snapshot);
            Assert.Equal(new(ConfigurationLayer.EnvironmentJson, null, new(JsonScalarErrorCode.InvalidJson, "$")), invalid.Error);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
