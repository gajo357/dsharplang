using System.Collections;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationSourceOrderTests : IDisposable
{
    private static readonly JsonScalarRecordSchema Service = new(
        [new("limit", JsonRecordFieldKind.Integer), new("label", JsonRecordFieldKind.String)]);
    private static readonly JsonScalarRecordSchema Settings = new(
        [new("port", JsonRecordFieldKind.Integer), new("region", JsonRecordFieldKind.String),
            new("service", JsonRecordFieldKind.Record, NestedSchema: Service)]);
    private static readonly byte[] Defaults = """{"port":80,"region":"default"}"""u8.ToArray();
    private static readonly ConfigurationEnvironmentBinding Port = new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-config-order-");

    [Fact]
    public void InvalidDefaultsPrecedeMissingBaseFile()
    {
        var result = ConfigurationFileResolver.Resolve(Settings, new(PathFor("private-missing-base.json"), true),
            defaults: "private-invalid-defaults"u8.ToArray());

        Assert.Null(result.Snapshot);
        Assert.Equal(new(ConfigurationLayer.Defaults, null, new(JsonScalarErrorCode.InvalidJson, "$")), result.Error);
        Assert.DoesNotContain("private-", result.Error.ToString());
    }

    [Fact]
    public void InvalidBasePrecedesProfileFileAndSuppliedCapture()
    {
        var basePath = PathFor("private-base.json");
        File.WriteAllText(basePath, """{"port":"private-bad-port"}""");
        var capture = new FailingCapture();
        var validations = 0;
        var registration = new ConfigurationRegistration(Settings,
            [new("active", new(PathFor("private-missing-profile.json"), true))], [Port], new(basePath, true),
            Defaults, _ => { validations++; return null; });

        var result = registration.ResolveCaptured("active", capture);

        Assert.Null(result.Snapshot);
        Assert.Equal(new(ConfigurationLayer.BaseJson, null, new(JsonScalarErrorCode.TypeMismatch, "$[\"port\"]")), result.Error);
        Assert.DoesNotContain("private-", result.Error.ToString());
        Assert.Equal(0, capture.Acquisitions);
        Assert.Equal(0, validations);
    }

    [Fact]
    public void MissingSelectedFilePrecedesApprovedProcessLookup()
    {
        var reads = 0;
        var registration = new ConfigurationRegistration(Settings,
            [new("active", new(PathFor("private-missing-profile.json"), true))], [Port], defaults: Defaults);

        var result = registration.ResolveProcess("active", _ => { reads++; throw new IOException("private-reader"); });

        Assert.Null(result.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentJson, ConfigurationFileProblem.Missing, null), result.Error);
        Assert.DoesNotContain("private-", result.Error.ToString());
        Assert.Equal(0, reads);
    }

    [Fact]
    public void CompleteSnapshotCanGatherRequiredFieldsFromDifferentLayers()
    {
        var basePath = PathFor("base.json");
        var profilePath = PathFor("profile.json");
        File.WriteAllText(basePath, """{"port":81,"service":{"label":"base"}}""");
        File.WriteAllText(profilePath, """{"port":82,"service":{"limit":8}}""");
        var validations = 0;
        var registration = new ConfigurationRegistration(Settings, [new("active", new(profilePath, true))],
            [Port], new(basePath, true), Defaults, _ => { validations++; return null; });

        var result = registration.ResolveCaptured("active", [new(Port.SourceKey, "83")]);

        Assert.Null(result.Error);
        var snapshot = Assert.IsType<JsonScalarRecord>(result.Snapshot);
        Assert.Equal(83, snapshot.ValueAt(0));
        Assert.Equal("default", snapshot.ValueAt(1));
        var service = Assert.IsType<JsonScalarRecord>(snapshot.ValueAt(2));
        Assert.Equal(8, service.ValueAt(0));
        Assert.Equal("base", service.ValueAt(1));
        Assert.Equal(1, validations);
    }

    public void Dispose() => directory.Delete(recursive: true);

    private string PathFor(string name) => Path.Combine(directory.FullName, name);

    private sealed class FailingCapture : IEnumerable<KeyValuePair<string, string>>
    {
        internal int Acquisitions { get; private set; }

        public IEnumerator<KeyValuePair<string, string>> GetEnumerator()
        {
            Acquisitions++;
            throw new IOException("private-capture");
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
