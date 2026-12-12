using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationRegistrationTests
{
    private static readonly JsonScalarRecordSchema Settings = new(
    [
        new("port", JsonRecordFieldKind.Integer),
        new("region", JsonRecordFieldKind.String),
        new("mode", JsonRecordFieldKind.String)
    ]);
    private static readonly ConfigurationEnvironmentBinding Port = new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);

    [Fact]
    public void RegistrationCapturesDeclaredSourcesAndDefaultsWithoutResolvingThem()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-registration-");
        try
        {
            var basePath = Path.Combine(directory.FullName, "base.json");
            var profilePath = Path.Combine(directory.FullName, "profile.json");
            var profiles = new[] { new ConfigurationFileProfile("active", new(profilePath, true)) };
            var bindings = new[] { Port };
            var defaults = """{"port":80,"region":"default","mode":"captured"}"""u8.ToArray();
            var validations = 0;
            var first = new ConfigurationRegistration(Settings, profiles, bindings, new(basePath, true), defaults,
                _ => { validations++; return null; });
            Assert.Equal(0, validations);

            profiles[0] = new("active", null);
            bindings[0] = Port with { SourceKey = "OTHER_PORT" };
            var secondDefaults = """{"port":81,"region":"other","mode":"second"}"""u8.ToArray();
            var second = new ConfigurationRegistration(Settings, profiles, bindings, defaults: secondDefaults);
            Array.Fill(defaults, (byte)'?');
            Array.Fill(secondDefaults, (byte)'?');
            Array.Clear(profiles);
            Array.Clear(bindings);

            File.WriteAllText(basePath, """{"port":82}""");
            File.WriteAllText(profilePath, """{"region":"profile"}""");
            var firstResult = first.ResolveProcess("active", key =>
            {
                Assert.Equal("APP_PORT", key);
                return "83";
            });
            var secondResult = second.ResolveProcess("active", key =>
            {
                Assert.Equal("OTHER_PORT", key);
                return "84";
            });

            Assert.Null(firstResult.Error);
            Assert.Null(secondResult.Error);
            var firstSettings = Assert.IsType<JsonScalarRecord>(firstResult.Snapshot);
            var secondSettings = Assert.IsType<JsonScalarRecord>(secondResult.Snapshot);
            Assert.Equal(83, firstSettings.ValueAt(0));
            Assert.Equal("profile", firstSettings.ValueAt(1));
            Assert.Equal("captured", firstSettings.ValueAt(2));
            Assert.Equal(84, secondSettings.ValueAt(0));
            Assert.Equal("other", secondSettings.ValueAt(1));
            Assert.Equal("second", secondSettings.ValueAt(2));
            Assert.Equal(1, validations);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void RegistrationPreservesRequiredSourceFailureAndAbsentVersusEmptyDefaults()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-registration-");
        try
        {
            var missingPath = Path.Combine(directory.FullName, "private-missing-fixture.json");
            var basePath = Path.Combine(directory.FullName, "base.json");
            File.WriteAllText(basePath, """{"port":80,"region":"base","mode":"base"}""");
            ConfigurationFileProfile[] profiles = [new("required", new(missingPath, true)), new("no-file", null)];
            var absentDefaults = new ConfigurationRegistration(Settings, profiles, [], new(basePath, true));
            var emptyDefaults = new ConfigurationRegistration(Settings, profiles, [], new(basePath, true),
                ReadOnlyMemory<byte>.Empty);

            var missing = absentDefaults.ResolveProcess("required");
            Assert.Null(missing.Snapshot);
            Assert.Equal(new(ConfigurationLayer.EnvironmentJson, ConfigurationFileProblem.Missing, null), missing.Error);
            var accepted = absentDefaults.ResolveProcess("no-file");
            Assert.Null(accepted.Error);
            Assert.IsType<JsonScalarRecord>(accepted.Snapshot);
            var invalid = emptyDefaults.ResolveProcess("no-file");
            Assert.Null(invalid.Snapshot);
            Assert.Equal(new(ConfigurationLayer.Defaults, null, new(JsonScalarErrorCode.InvalidJson, "$")), invalid.Error);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
