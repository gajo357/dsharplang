using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationCapturedKeyTextTests
{
    private static readonly JsonScalarRecordSchema Settings = new(
    [
        new("port", JsonRecordFieldKind.Integer),
        new("theme", JsonRecordFieldKind.String)
    ]);
    private static readonly byte[] Defaults = """{"port":80,"theme":"default"}"""u8.ToArray();
    private static readonly string[] MalformedKeys = ["private-high-\uD800", "private-low-\uDC00"];

    [Fact]
    public void MatchingMalformedApprovedKeyCannotPublishAnOverride()
    {
        var validations = 0;
        foreach (var key in MalformedKeys)
        {
            var binding = new ConfigurationEnvironmentBinding(key, "port", ConfigurationEnvironmentFormat.Json);
            var result = ConfigurationEnvironmentResolver.Resolve(Settings, [binding], [new(key, "89")],
                defaults: Defaults, validateDomain: _ => { validations++; return null; });

            Assert.Equal(InvalidPortBinding(), result.Error);
            Assert.Null(result.Snapshot);
            Assert.DoesNotContain("private-", result.Error.ToString());
        }
        Assert.Equal(0, validations);
    }

    [Fact]
    public void AnUnusedMalformedKeyDeclarationStopsFileAndCaptureAcquisition()
    {
        WithFixture(directory =>
        {
            var file = new ConfigurationJsonFile(Path.Combine(directory.FullName, "private-missing.json"), Required: true);
            var theme = new ConfigurationEnvironmentBinding("APP_THEME", "theme", ConfigurationEnvironmentFormat.Text);
            var captures = 0;
            var validations = 0;
            foreach (var key in MalformedKeys)
            {
                var port = new ConfigurationEnvironmentBinding(key, "port", ConfigurationEnvironmentFormat.Json);
                foreach (ConfigurationJsonFile? selected in new ConfigurationJsonFile?[] { file, null })
                {
                    var registration = new ConfigurationRegistration(Settings, [new("active", selected)], [theme, port],
                        defaults: Defaults, validateDomain: _ => { validations++; return null; });

                    var result = registration.ResolveCaptured("active", Capture());

                    Assert.Equal(InvalidPortBinding(), result.Error);
                    Assert.Null(result.Snapshot);
                    Assert.DoesNotContain("private-", result.Error.ToString());
                }
            }
            Assert.Equal(0, captures);
            Assert.Equal(0, validations);

            IEnumerable<KeyValuePair<string, string>> Capture()
            {
                captures++;
                yield return new("APP_THEME", "override");
            }
        });
    }

    [Fact]
    public void WellFormedCapturedKeysKeepOrdinalMatchingAndFileFallback()
    {
        WithFixture(directory =>
        {
            const string composed = "APP_caf\u00E9_\U0001F4A1";
            const string decomposed = "APP_cafe\u0301_\U0001F4A1";
            var path = Path.Combine(directory.FullName, "profile.json");
            File.WriteAllText(path, """{"port":81,"theme":"file"}""");
            var registration = new ConfigurationRegistration(Settings, [new("active", new(path, Required: true))],
                [
                    new(composed, "port", ConfigurationEnvironmentFormat.Json),
                    new(decomposed, "theme", ConfigurationEnvironmentFormat.Text)
                ], defaults: Defaults);

            var overridden = registration.ResolveCaptured("active", [new(composed, "82"), new(decomposed, "capture")]);
            var fallback = registration.ResolveCaptured("active", [new(decomposed, "capture")]);

            Assert.Null(overridden.Error);
            var snapshot = Assert.IsType<JsonScalarRecord>(overridden.Snapshot);
            Assert.Equal(82, snapshot.ValueAt(0));
            Assert.Equal("capture", snapshot.ValueAt(1));
            Assert.Null(fallback.Error);
            snapshot = Assert.IsType<JsonScalarRecord>(fallback.Snapshot);
            Assert.Equal(81, snapshot.ValueAt(0));
            Assert.Equal("capture", snapshot.ValueAt(1));
        });
    }

    private static ConfigurationResolutionError InvalidPortBinding() =>
        new(ConfigurationLayer.EnvironmentValues, null, null,
            new(ConfigurationEnvironmentProblem.InvalidBinding, "$[\"port\"]"));

    private static void WithFixture(Action<DirectoryInfo> check)
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-captured-key-text-");
        try { check(directory); }
        finally { directory.Delete(recursive: true); }
    }
}
