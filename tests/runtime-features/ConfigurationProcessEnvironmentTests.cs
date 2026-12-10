using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationProcessEnvironmentTests
{
    private static readonly JsonScalarRecordSchema Settings = new(
    [
        new("port", JsonRecordFieldKind.Integer), new("label", JsonRecordFieldKind.String)
    ]);
    private static readonly byte[] Defaults = """{"port":80,"label":"default"}"""u8.ToArray();

    [Fact]
    public void ReadsAnApprovedProcessVariableAndKeepsTheResolvedValue()
    {
        var key = $"DSHARP_CONFIG_TEST_{Guid.NewGuid():N}";
        var previous = Environment.GetEnvironmentVariable(key);
        try
        {
            Environment.SetEnvironmentVariable(key, "93");
            var result = ConfigurationEnvironmentResolver.ResolveProcess(Settings,
                [new(key, "port", ConfigurationEnvironmentFormat.Json)], defaults: Defaults);
            Environment.SetEnvironmentVariable(key, "94");

            Assert.Null(result.Error);
            var snapshot = Assert.IsType<JsonScalarRecord>(result.Snapshot);
            Assert.Equal(93, snapshot.ValueAt(0));
            Assert.Equal("default", snapshot.ValueAt(1));
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, previous);
        }
    }

    [Fact]
    public void ReadsOnlyRegisteredKeysOnceAndDistinguishesAbsentFromEmpty()
    {
        var calls = new List<string>();
        var values = new Dictionary<string, string> { ["APP_LABEL"] = "", ["OTHER_SECRET"] = "protected-value" };
        var bindings = new ConfigurationEnvironmentBinding[]
        {
            new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json), new("APP_LABEL", "label", ConfigurationEnvironmentFormat.Text)
        };
        var result = ConfigurationEnvironmentResolver.ResolveProcess(Settings, bindings,
            defaults: Defaults, readVariable: key =>
            {
                calls.Add(key);
                bindings[1] = new("OTHER_SECRET", "label", ConfigurationEnvironmentFormat.Text);
                return values.GetValueOrDefault(key);
            });

        Assert.Equal(new[] { "APP_LABEL", "APP_PORT" }, calls.Order(StringComparer.Ordinal));
        Assert.Null(result.Error);
        var snapshot = Assert.IsType<JsonScalarRecord>(result.Snapshot);
        Assert.Equal(80, snapshot.ValueAt(0));
        Assert.Equal("", snapshot.ValueAt(1));
    }

    [Fact]
    public void ValidatesBindingsBeforeReadingAndRedactsSourceFailures()
    {
        var port = new ConfigurationEnvironmentBinding("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);
        var reads = 0;
        var domainChecks = 0;
        string? ReadFailure(string key)
        {
            reads++;
            throw new UnauthorizedAccessException($"{key}=protected-source-value");
        }

        var invalid = ConfigurationEnvironmentResolver.ResolveProcess(Settings,
            [port, new("INVALID=KEY", "label", ConfigurationEnvironmentFormat.Text)], defaults: Defaults, readVariable: ReadFailure);
        Assert.Null(invalid.Snapshot);
        Assert.Equal(Error(ConfigurationEnvironmentProblem.InvalidBinding, "$[\"label\"]"), invalid.Error);

        var invalidUnicode = ConfigurationEnvironmentResolver.ResolveProcess(Settings,
            [port, new("INVALID_\ud800", "label", ConfigurationEnvironmentFormat.Text)], defaults: Defaults, readVariable: ReadFailure);
        Assert.Null(invalidUnicode.Snapshot);
        Assert.Equal(Error(ConfigurationEnvironmentProblem.InvalidBinding, "$[\"label\"]"), invalidUnicode.Error);

        var duplicate = ConfigurationEnvironmentResolver.ResolveProcess(Settings,
            [port, new("APP_PORT", "label", ConfigurationEnvironmentFormat.Text)], defaults: Defaults, readVariable: ReadFailure);
        Assert.Null(duplicate.Snapshot);
        Assert.Equal(Error(ConfigurationEnvironmentProblem.AmbiguousBinding, "$[\"label\"]"), duplicate.Error);
        if (OperatingSystem.IsWindows())
        {
            var alias = ConfigurationEnvironmentResolver.ResolveProcess(Settings,
                [port, new("app_port", "label", ConfigurationEnvironmentFormat.Text)], defaults: Defaults, readVariable: ReadFailure);
            Assert.Null(alias.Snapshot);
            Assert.Equal(Error(ConfigurationEnvironmentProblem.AmbiguousBinding, "$[\"label\"]"), alias.Error);
        }
        Assert.Equal(0, reads);

        var failed = ConfigurationEnvironmentResolver.ResolveProcess(Settings, [port], defaults: Defaults,
            validateDomain: _ => { domainChecks++; return null; }, readVariable: ReadFailure);
        Assert.Null(failed.Snapshot);
        Assert.Equal(Error(ConfigurationEnvironmentProblem.ReadFailed, "$[\"port\"]"), failed.Error);
        Assert.Equal(1, reads);
        Assert.Equal(0, domainChecks);
    }

    private static ConfigurationResolutionError Error(ConfigurationEnvironmentProblem problem, string path) =>
        new(ConfigurationLayer.EnvironmentValues, null, null, new(problem, path));
}
