using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationUnicodePathTests
{
    private static readonly JsonScalarRecordSchema Settings = new([new("port", JsonRecordFieldKind.Integer)]);
    private static readonly byte[] Defaults = """{"port":80}"""u8.ToArray();
    private static readonly ConfigurationEnvironmentBinding Port = new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);

    [Fact]
    public void MalformedBasePathPreventsResolutionBeforeProcessOrDomainCallbacks()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-unicode-path-");
        try
        {
            var processReads = 0;
            var validations = 0;
            foreach (var path in new[] { "private-\uD800.json", "private-\uDC00.json" })
            {
                foreach (var required in new[] { false, true })
                {
                    var registration = new ConfigurationRegistration(Settings, [new("active", null)], [Port],
                        new(Path.Combine(directory.FullName, path), required), Defaults, _ => { validations++; return null; });

                    var result = registration.ResolveProcess("active", _ => { processReads++; return "89"; });

                    Assert.Null(result.Snapshot);
                    Assert.Equal(new(ConfigurationLayer.BaseJson, ConfigurationFileProblem.InvalidPath, null), result.Error);
                    Assert.DoesNotContain("private-", result.Error.ToString());
                }
            }
            Assert.Equal(0, processReads);
            Assert.Equal(0, validations);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void MalformedSelectedPathPrecedesTheMissingRequiredBaseFile()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-unicode-path-");
        try
        {
            var baseFile = new ConfigurationJsonFile(Path.Combine(directory.FullName, "missing.json"), true);
            var selectedFile = new ConfigurationJsonFile(Path.Combine(directory.FullName, "private-\uDFFF.json"), false);
            var registration = new ConfigurationRegistration(Settings, [new("active", selectedFile)], [], baseFile, Defaults);

            var result = registration.ResolveCaptured("active", []);

            Assert.Null(result.Snapshot);
            Assert.Equal(new(ConfigurationLayer.EnvironmentJson, ConfigurationFileProblem.InvalidPath, null), result.Error);
            Assert.DoesNotContain("private-", result.Error.ToString());
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void ActiveProfileReadsAWellFormedUnicodeFilename()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-unicode-path-");
        try
        {
            var path = Path.Combine(directory.FullName, "r\u00E9glages-\U0001D11E.json");
            File.WriteAllText(path, """{"port":81}""");
            var missing = new ConfigurationJsonFile(Path.Combine(directory.FullName, "missing-\U0001D11E.json"), false);
            var unused = new ConfigurationJsonFile(Path.Combine(directory.FullName, "unused-\uD800.json"), true);
            var registration = new ConfigurationRegistration(Settings, [new("inactive", unused), new("active", new(path, true))],
                [], missing, Defaults);

            var result = registration.ResolveCaptured("active", []);

            Assert.Null(result.Error);
            Assert.Equal(81, Assert.IsType<JsonScalarRecord>(result.Snapshot).ValueAt(0));
        }
        finally { directory.Delete(recursive: true); }
    }
}
