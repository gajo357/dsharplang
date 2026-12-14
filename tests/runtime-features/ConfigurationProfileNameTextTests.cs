using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationProfileNameTextTests
{
    private static readonly JsonScalarRecordSchema Settings = new([new("port", JsonRecordFieldKind.Integer)]);
    private static readonly ConfigurationEnvironmentBinding Port = new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);
    private static readonly byte[] Defaults = """{"port":80}"""u8.ToArray();
    private static readonly string[] MalformedNames = ["private-high-\uD800", "private-low-\uDC00"];

    [Fact]
    public void AMatchingMalformedSelectionStillFailsBeforeProcessAndDomainCallbacks()
    {
        var reads = 0;
        var validations = 0;
        foreach (var name in MalformedNames)
        {
            var registration = new ConfigurationRegistration(Settings, [new(name, null)], [Port],
                defaults: Defaults, validateDomain: _ => { validations++; return null; });

            var result = registration.ResolveProcess(name, _ => { reads++; return "81"; });

            Assert.Equal(new(ConfigurationLayer.EnvironmentJson, null, null,
                ProfileProblem: ConfigurationProfileProblem.InvalidSelection), result.Error);
            Assert.Null(result.Snapshot);
            Assert.DoesNotContain("private-", result.Error.ToString());
        }
        Assert.Equal(0, reads);
        Assert.Equal(0, validations);
    }

    [Fact]
    public void AnUnusedMalformedDeclarationFailsBeforeFileOrCaptureAcquisition()
    {
        WithFixture(directory =>
        {
            var missing = new ConfigurationJsonFile(Path.Combine(directory.FullName, "private-missing.json"), Required: true);
            var captures = 0;
            var validations = 0;
            foreach (var name in MalformedNames)
            {
                foreach (ConfigurationJsonFile? file in new ConfigurationJsonFile?[] { missing, null })
                {
                    var registration = new ConfigurationRegistration(Settings, [new("active", file), new(name, null)], [Port],
                        defaults: Defaults, validateDomain: _ => { validations++; return null; });

                    var result = registration.ResolveCaptured("active", Capture());

                    Assert.Equal(new(ConfigurationLayer.EnvironmentJson, null, null,
                        ProfileProblem: ConfigurationProfileProblem.InvalidDeclaration), result.Error);
                    Assert.Null(result.Snapshot);
                    Assert.DoesNotContain("private-", result.Error.ToString());
                }
            }
            Assert.Equal(0, captures);
            Assert.Equal(0, validations);

            IEnumerable<KeyValuePair<string, string>> Capture()
            {
                captures++;
                yield return new("APP_PORT", "83");
            }
        });
    }

    [Fact]
    public void WellFormedSupplementaryNamesKeepOrdinalProfileSelection()
    {
        WithFixture(directory =>
        {
            const string composed = "caf\u00E9-\U0001F4A1";
            const string decomposed = "cafe\u0301-\U0001F4A1";
            var first = Path.Combine(directory.FullName, "first.json");
            var second = Path.Combine(directory.FullName, "second.json");
            File.WriteAllText(first, """{"port":81}""");
            File.WriteAllText(second, """{"port":82}""");
            var registration = new ConfigurationRegistration(Settings,
                [new(composed, new(first, Required: true)), new(decomposed, new(second, Required: true))],
                [], defaults: Defaults);

            var firstResult = registration.ResolveCaptured(composed, []);
            var secondResult = registration.ResolveCaptured(decomposed, []);

            Assert.Null(firstResult.Error);
            Assert.Equal(81, Assert.IsType<JsonScalarRecord>(firstResult.Snapshot).ValueAt(0));
            Assert.Null(secondResult.Error);
            Assert.Equal(82, Assert.IsType<JsonScalarRecord>(secondResult.Snapshot).ValueAt(0));
        });
    }

    private static void WithFixture(Action<DirectoryInfo> check)
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-profile-name-text-");
        try { check(directory); }
        finally { directory.Delete(recursive: true); }
    }
}
