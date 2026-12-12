using System.Text;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationFileLimitTests
{
    private static readonly JsonScalarRecordSchema Settings = new([new("region", JsonRecordFieldKind.String)]);
    private static readonly byte[] Defaults = """{"region":"default"}"""u8.ToArray();

    [Fact]
    public void SelectedFileAtTheExactUtf8ByteLimitSucceeds()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-file-limit-");
        try
        {
            var path = Path.Combine(directory.FullName, "selected.json");
            var json = """{"region":"café"}""".PadRight(4100);
            var bytes = Encoding.UTF8.GetBytes(json);
            File.WriteAllBytes(path, bytes);
            var registration = new ConfigurationRegistration(Settings, [new("active", new(path, true, bytes.Length))],
                [], defaults: Defaults);

            var result = registration.ResolveProcess("active");
            Assert.Null(result.Error);
            Assert.Equal("café", Assert.IsType<JsonScalarRecord>(result.Snapshot).ValueAt(0));

            var tooSmall = ConfigurationFileResolver.Resolve(Settings, new(path, true, json.Length));
            Assert.Null(tooSmall.Snapshot);
            Assert.Equal(new(ConfigurationLayer.BaseJson, ConfigurationFileProblem.SizeLimitExceeded, null), tooSmall.Error);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void PresentOversizedOptionalFileFailsBeforeParsingOrDomainValidation()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-file-limit-");
        try
        {
            var path = Path.Combine(directory.FullName, "private-fixture.json");
            File.WriteAllText(path, "private-oversize-fixture");
            var validations = 0;
            var registration = new ConfigurationRegistration(Settings, [new("active", new(path, false, 8))],
                [], defaults: Defaults, validateDomain: _ => { validations++; return null; });

            var oversized = registration.ResolveProcess("active");
            Assert.Null(oversized.Snapshot);
            Assert.Equal(new(ConfigurationLayer.EnvironmentJson, ConfigurationFileProblem.SizeLimitExceeded, null),
                oversized.Error);
            Assert.Equal(0, validations);

            File.Delete(path);
            var absent = registration.ResolveProcess("active");
            Assert.Null(absent.Error);
            Assert.Equal("default", Assert.IsType<JsonScalarRecord>(absent.Snapshot).ValueAt(0));
            Assert.Equal(1, validations);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void NonpositiveLimitIsAConfigurationErrorEvenForAMissingOptionalFile()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-file-limit-");
        try
        {
            var path = Path.Combine(directory.FullName, "private-missing-fixture.json");
            foreach (var limit in new[] { 0, -1 })
            {
                var result = ConfigurationFileResolver.Resolve(Settings, new(path, false, limit), defaults: Defaults);
                Assert.Null(result.Snapshot);
                Assert.Equal(new(ConfigurationLayer.BaseJson, ConfigurationFileProblem.InvalidSizeLimit, null), result.Error);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
