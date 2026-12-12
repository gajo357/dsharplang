using System.Text;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationFilePreambleTests : IDisposable
{
    private const string MarkedPort = "\uFEFF{\"port\":82}";
    private static readonly byte[] Defaults = """{"port":80,"region":"default"}"""u8.ToArray();
    private static readonly JsonScalarRecordSchema Settings = new(
        [new("port", JsonRecordFieldKind.Integer), new("region", JsonRecordFieldKind.String)]);
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-config-preamble-");

    [Fact]
    public void LeadingUtf8MarkWorksInBothRegisteredFilesAtTheRawByteLimit()
    {
        var basePath = Path.Combine(directory.FullName, "base.json");
        var profilePath = Path.Combine(directory.FullName, "profile.json");
        File.WriteAllBytes(basePath, Encoding.UTF8.GetBytes("\uFEFF{\"port\":81,\"region\":\"café\"}"));
        var profileBytes = Encoding.UTF8.GetBytes(MarkedPort);
        File.WriteAllBytes(profilePath, profileBytes);
        var registration = new ConfigurationRegistration(Settings, [new("active", new(profilePath, true, profileBytes.Length))],
            [], new(basePath, true), Defaults);

        var result = registration.ResolveCaptured("active", []);
        Assert.Null(result.Error);
        var snapshot = Assert.IsType<JsonScalarRecord>(result.Snapshot);
        Assert.Equal(82, snapshot.ValueAt(0));
        Assert.Equal("café", snapshot.ValueAt(1));
    }

    [Fact]
    public void RawByteLimitIncludesTheMarkAndPreventsValidation()
    {
        var profilePath = Path.Combine(directory.FullName, "private-profile.json");
        var profileBytes = Encoding.UTF8.GetBytes(MarkedPort);
        File.WriteAllBytes(profilePath, profileBytes);
        var validations = 0;
        var result = ConfigurationFileResolver.Resolve(Settings,
            environmentJson: new(profilePath, false, profileBytes.Length - 1), defaults: Defaults,
            validateDomain: _ => { validations++; return null; });

        Assert.Null(result.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentJson, ConfigurationFileProblem.SizeLimitExceeded, null), result.Error);
        Assert.DoesNotContain("private-profile", result.Error.ToString());
        Assert.Equal(0, validations);
    }

    [Fact]
    public void OnlyOneLeadingUtf8MarkIsAcceptedAndOnlyInFiles()
    {
        var profilePath = Path.Combine(directory.FullName, "private-profile.json");
        var validations = 0;
        byte[][] malformedFiles =
        [
            Encoding.UTF8.GetBytes("\uFEFF" + MarkedPort),
            Encoding.UTF8.GetBytes(" " + MarkedPort),
            [0xef, 0xbb],
            Encoding.Unicode.GetBytes(MarkedPort)
        ];
        foreach (var bytes in malformedFiles)
        {
            File.WriteAllBytes(profilePath, bytes);
            var invalid = ConfigurationFileResolver.Resolve(Settings, environmentJson: new(profilePath, false), defaults: Defaults,
                validateDomain: _ => { validations++; return null; });
            Assert.Null(invalid.Snapshot);
            Assert.Equal(new(ConfigurationLayer.EnvironmentJson, null, new(JsonScalarErrorCode.InvalidJson, "$")), invalid.Error);
            Assert.DoesNotContain("private-profile", invalid.Error.ToString());
        }
        Assert.Equal(0, validations);

        var markedBytes = Encoding.UTF8.GetBytes(MarkedPort);
        var markedDefaults = ConfigurationFileResolver.Resolve(Settings, defaults: markedBytes);
        Assert.Null(markedDefaults.Snapshot);
        Assert.Equal(new(ConfigurationLayer.Defaults, null, new(JsonScalarErrorCode.InvalidJson, "$")), markedDefaults.Error);
        var markedValues = ConfigurationFileResolver.Resolve(Settings, defaults: Defaults, environmentValues: markedBytes);
        Assert.Null(markedValues.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentValues, null, new(JsonScalarErrorCode.InvalidJson, "$")), markedValues.Error);
    }

    public void Dispose() => directory.Delete(recursive: true);
}
