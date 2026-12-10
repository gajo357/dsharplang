using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationFileTests : IDisposable
{
    private static readonly JsonScalarRecordSchema Settings = new(
    [
        new("port", JsonRecordFieldKind.Integer),
        new("theme", JsonRecordFieldKind.String),
        new("debug", JsonRecordFieldKind.Boolean)
    ]);
    private static readonly byte[] Defaults = """{"port":80,"theme":"default","debug":false}"""u8.ToArray();
    private readonly string directory = Directory.CreateTempSubdirectory("dsharp-config-files-").FullName;

    [Fact]
    public void ExplicitFilesApplyPrecedenceAndProduceAnOwnedSnapshot()
    {
        var basePath = Path.Combine(directory, "base.json");
        var environmentPath = Path.Combine(directory, "selected.json");
        File.WriteAllText(basePath, """{"port":81,"theme":"base"}""");
        File.WriteAllText(environmentPath, """{"port":82,"debug":true}""");
        var environmentValues = """{"port":83}"""u8.ToArray();

        var result = ConfigurationFileResolver.Resolve(Settings, new(basePath, Required: true),
            new(environmentPath, Required: true), Defaults, environmentValues);
        File.WriteAllText(basePath, """{"theme":"later"}""");
        File.Delete(environmentPath);

        Assert.Null(result.Error);
        var snapshot = Assert.IsType<JsonScalarRecord>(result.Snapshot);
        Assert.Equal(83, snapshot.ValueAt(0));
        Assert.Equal("base", snapshot.ValueAt(1));
        Assert.Equal(true, snapshot.ValueAt(2));
    }

    [Fact]
    public void SkipsMissingOptionalFilesAndReportsMissingRequiredFilesByRole()
    {
        var missingFile = Path.Combine(directory, "protected-filename.json");
        var missingDirectory = Path.Combine(directory, "absent", "settings.json");
        var optional = ConfigurationFileResolver.Resolve(Settings, new(missingFile, Required: false),
            new(missingDirectory, Required: false), Defaults);
        Assert.Null(optional.Error);
        Assert.Equal(80, Assert.IsType<JsonScalarRecord>(optional.Snapshot).ValueAt(0));

        var requiredBase = ConfigurationFileResolver.Resolve(Settings, new(missingFile, Required: true), defaults: Defaults);
        Assert.Null(requiredBase.Snapshot);
        Assert.Equal(new(ConfigurationLayer.BaseJson, ConfigurationFileProblem.Missing, null), requiredBase.Error);

        var requiredEnvironment = ConfigurationFileResolver.Resolve(Settings,
            environmentJson: new(missingDirectory, Required: true), defaults: Defaults);
        Assert.Null(requiredEnvironment.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentJson, ConfigurationFileProblem.Missing, null), requiredEnvironment.Error);
    }

    [Fact]
    public void ExistingInvalidSourcesFailClosedEvenWhenOptional()
    {
        var path = Path.Combine(directory, "protected-filename.json");
        File.WriteAllText(path, "{\"port\":");
        var malformed = ConfigurationFileResolver.Resolve(Settings, environmentJson: new(path, Required: false), defaults: Defaults);
        Assert.Null(malformed.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentJson, null, new(JsonScalarErrorCode.InvalidJson, "$")), malformed.Error);

        File.WriteAllText(path, """{"port":"protected-value"}""");
        var invalid = ConfigurationFileResolver.Resolve(Settings, new(path, Required: false), defaults: Defaults);
        Assert.Null(invalid.Snapshot);
        Assert.Equal(new(ConfigurationLayer.BaseJson, null, new(JsonScalarErrorCode.TypeMismatch, "$[\"port\"]")), invalid.Error);

        var unreadable = ConfigurationFileResolver.Resolve(Settings, new(directory, Required: false), defaults: Defaults);
        Assert.Null(unreadable.Snapshot);
        Assert.Equal(ConfigurationLayer.BaseJson, unreadable.Error?.Layer);
        Assert.True(unreadable.Error?.FileProblem is ConfigurationFileProblem.AccessDenied or ConfigurationFileProblem.ReadFailed);
        Assert.Null(unreadable.Error?.BindingError);

        var relative = ConfigurationFileResolver.Resolve(Settings, new("protected-filename.json", Required: false), defaults: Defaults);
        Assert.Null(relative.Snapshot);
        Assert.Equal(new(ConfigurationLayer.BaseJson, ConfigurationFileProblem.InvalidPath, null), relative.Error);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
