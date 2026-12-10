using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationEnvironmentTests
{
    private static readonly JsonScalarRecordSchema Settings = new(
    [
        new("port", JsonRecordFieldKind.Integer),
        new("theme", JsonRecordFieldKind.String),
        new("note", JsonRecordFieldKind.NullableString, Optional: true)
    ]);
    private static readonly byte[] Defaults = """{"port":80,"theme":"default","note":"default"}"""u8.ToArray();
    private static readonly ConfigurationEnvironmentBinding[] Bindings =
    [
        new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json),
        new("APP_THEME", "theme", ConfigurationEnvironmentFormat.Text),
        new("APP_NOTE", "note", ConfigurationEnvironmentFormat.Json)
    ];

    [Fact]
    public void OnlyPresentMappedKeysOverrideLowerLayersUsingTheirSelectedFormat()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-env-");
        try
        {
            var path = Path.Combine(directory.FullName, "base.json");
            File.WriteAllText(path, """{"port":81,"theme":"base"}""");
            var file = new ConfigurationJsonFile(path, Required: true);

            var absent = ConfigurationEnvironmentResolver.Resolve(Settings, Bindings, [], file, defaults: Defaults);
            Assert.Null(absent.Error);
            var fallback = Assert.IsType<JsonScalarRecord>(absent.Snapshot);
            Assert.Equal(81, fallback.ValueAt(0));
            Assert.Equal("base", fallback.ValueAt(1));
            Assert.Equal("default", fallback.ValueAt(2));

            var captured = new List<KeyValuePair<string, string>>
            {
                new("APP_NOTE", "null"), new("APP_THEME", "false"), new("APP_PORT", "83")
            };
            var resolved = ConfigurationEnvironmentResolver.Resolve(Settings, Bindings, captured, file, defaults: Defaults);
            captured.Clear();

            Assert.Null(resolved.Error);
            var snapshot = Assert.IsType<JsonScalarRecord>(resolved.Snapshot);
            Assert.Equal(83, snapshot.ValueAt(0));
            Assert.Equal("false", snapshot.ValueAt(1));
            Assert.Null(snapshot.ValueAt(2));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void PresentInvalidValuesFailWithoutReturningTheirContents()
    {
        Reject(Bindings, [new("APP_PORT", "protected-value")], ConfigurationEnvironmentProblem.InvalidValue, "$[\"port\"]");
        Reject(Bindings, [new("APP_THEME", "\ud800protected-value")], ConfigurationEnvironmentProblem.InvalidValue, "$[\"theme\"]");
        var deepValue = new string('[', 64) + "null" + new string(']', 64);
        Reject(Bindings, [new("APP_NOTE", deepValue)], ConfigurationEnvironmentProblem.InvalidValue, "$[\"note\"]");

        var invalidType = ConfigurationEnvironmentResolver.Resolve(Settings, Bindings,
            [new("APP_PORT", "\"protected-value\"")], defaults: Defaults);
        Assert.Null(invalidType.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentValues, null, new(JsonScalarErrorCode.TypeMismatch, "$[\"port\"]")),
            invalidType.Error);
    }

    [Fact]
    public void RejectsInvalidAndAmbiguousRegistrationsAndCapturedKeys()
    {
        Reject([new("PROTECTED_KEY", "protected-field", ConfigurationEnvironmentFormat.Text)], [],
            ConfigurationEnvironmentProblem.InvalidBinding, "$");
        Reject([Bindings[0], new("APP_PORT", "theme", ConfigurationEnvironmentFormat.Text)], [],
            ConfigurationEnvironmentProblem.AmbiguousBinding, "$[\"theme\"]");
        Reject([Bindings[0], new("SECOND_PORT", "port", ConfigurationEnvironmentFormat.Json)], [],
            ConfigurationEnvironmentProblem.AmbiguousBinding, "$[\"port\"]");
        Reject(Bindings, [new("app_port", "protected-value")], ConfigurationEnvironmentProblem.UnknownKey, "$");
        Reject(Bindings, [new("APP_PORT", "83"), new("APP_PORT", "82")],
            ConfigurationEnvironmentProblem.DuplicateKey, "$[\"port\"]");
    }

    private static void Reject(ConfigurationEnvironmentBinding[] bindings, KeyValuePair<string, string>[] values,
        ConfigurationEnvironmentProblem problem, string path)
    {
        var result = ConfigurationEnvironmentResolver.Resolve(Settings, bindings, values, defaults: Defaults);
        Assert.Null(result.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentValues, null, null, new(problem, path)), result.Error);
    }
}
