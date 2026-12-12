using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationNestedEnvironmentTests
{
    private const string ConnectionPath = "$[\"connection\"]";
    private const string LimitsPath = ConnectionPath + "[\"limits\"]";
    private const string MinimumPath = LimitsPath + "[\"minimum\"]";
    private static readonly JsonScalarRecordSchema Limits = new(
    [
        new("minimum", JsonRecordFieldKind.Integer),
        new("upper.bound", JsonRecordFieldKind.Integer),
        new("mode", JsonRecordFieldKind.String),
        new("data", JsonRecordFieldKind.NullableFieldValue, Optional: true)
    ]);
    private static readonly JsonScalarRecordSchema Connection = new(
    [
        new("limits", JsonRecordFieldKind.NullableRecord, NestedSchema: Limits),
        new("credential", JsonRecordFieldKind.String)
    ]);
    private static readonly JsonScalarRecordSchema Settings = new(
    [
        new("connection", JsonRecordFieldKind.Record, NestedSchema: Connection),
        new("replicas", JsonRecordFieldKind.RecordArray, NestedSchema: Limits)
    ]);
    private static readonly byte[] Defaults = """
        {"connection":{"limits":{"minimum":2,"upper.bound":5,"mode":"default"},"credential":"fixture"},"replicas":[]}
        """u8.ToArray();
    private static readonly ConfigurationEnvironmentBinding Minimum =
        new("APP_MINIMUM", "connection", ConfigurationEnvironmentFormat.Json, [0, 0]);
    private static readonly ConfigurationEnvironmentBinding Mode =
        new("APP_MODE", "connection", ConfigurationEnvironmentFormat.Text, [0, 2]);

    [Fact]
    public void ApprovedProcessKeysIndependentlyOverrideNestedFields()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-nested-environment-");
        try
        {
            var basePath = Path.Combine(directory.FullName, "base.json");
            var environmentPath = Path.Combine(directory.FullName, "environment.json");
            File.WriteAllText(basePath, """{"connection":{"limits":{"upper.bound":8},"credential":"base-fixture"}}""");
            File.WriteAllText(environmentPath, """{"connection":{"limits":{"upper.bound":12,"mode":"environment-file"}}}""");
            ConfigurationEnvironmentBinding upper = new("APP_UPPER", "connection", ConfigurationEnvironmentFormat.Json, [0, 1]);
            var readKeys = new List<string>();
            var validations = 0;

            string? Read(string key)
            {
                readKeys.Add(key);
                return key switch
                {
                    "APP_MINIMUM" => "11",
                    "APP_MODE" => "true",
                    "APP_UPPER" => null,
                    _ => throw new InvalidOperationException("Unexpected fixture key.")
                };
            }

            var result = ConfigurationEnvironmentResolver.ResolveProcess(Settings, [Minimum, Mode, upper],
                new(basePath, true), new(environmentPath, true), Defaults,
                validateDomain: candidate =>
                {
                    validations++;
                    var limits = LimitsOf(candidate);
                    return (int)limits.ValueAt(0)! <= (int)limits.ValueAt(1)! ? null : new(0, [0, 1]);
                }, readVariable: Read);

            Assert.Null(result.Error);
            var snapshot = Assert.IsType<JsonScalarRecord>(result.Snapshot);
            var limits = LimitsOf(snapshot);
            Assert.Equal(11, limits.ValueAt(0));
            Assert.Equal(12, limits.ValueAt(1));
            Assert.Equal("true", limits.ValueAt(2));
            Assert.Equal("base-fixture", Assert.IsType<JsonScalarRecord>(snapshot.ValueAt(0)).ValueAt(1));
            Assert.Equal(["APP_MINIMUM", "APP_MODE", "APP_UPPER"], readKeys);
            Assert.Equal(1, validations);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void InvalidAndOverlappingRegistrationsFailBeforeReadingProcessKeys()
    {
        ConfigurationEnvironmentBinding parent = new("APP_CONNECTION", "connection", ConfigurationEnvironmentFormat.Json);
        ConfigurationEnvironmentBinding child = new("APP_LIMITS", "connection", ConfigurationEnvironmentFormat.Json, [0]);
        (ConfigurationEnvironmentBinding[] Bindings, ConfigurationEnvironmentProblem Problem, string Path)[] examples =
        [
            ([Minimum, Minimum with { SourceKey = "OTHER_MIN" }], ConfigurationEnvironmentProblem.AmbiguousBinding, MinimumPath),
            ([Minimum, Mode with { SourceKey = Minimum.SourceKey }], ConfigurationEnvironmentProblem.AmbiguousBinding, LimitsPath + "[\"mode\"]"),
            ([parent, Minimum], ConfigurationEnvironmentProblem.AmbiguousBinding, MinimumPath),
            ([Minimum, parent], ConfigurationEnvironmentProblem.AmbiguousBinding, ConnectionPath),
            ([child, Minimum], ConfigurationEnvironmentProblem.AmbiguousBinding, MinimumPath),
            ([Minimum, child], ConfigurationEnvironmentProblem.AmbiguousBinding, LimitsPath),
            ([Minimum with { ChildFieldIndices = [0, -1] }], ConfigurationEnvironmentProblem.InvalidBinding, "$"),
            ([Minimum with { ChildFieldIndices = [1, 0] }], ConfigurationEnvironmentProblem.InvalidBinding, "$"),
            ([Minimum with { FieldName = "replicas", ChildFieldIndices = [0] }], ConfigurationEnvironmentProblem.InvalidBinding, "$"),
            ([Minimum with { FieldName = "private-fixture-field" }], ConfigurationEnvironmentProblem.InvalidBinding, "$")
        ];
        var reads = 0;
        foreach (var example in examples)
        {
            var result = ConfigurationEnvironmentResolver.ResolveProcess(Settings, example.Bindings, defaults: Defaults,
                readVariable: _ => { reads++; return null; });
            Assert.Null(result.Snapshot);
            Assert.Equal(EnvironmentError(example.Problem, example.Path), result.Error);
        }
        Assert.Equal(0, reads);
    }

    [Fact]
    public void NestedValuesRespectTypedDiagnosticsAndTheWholeLayerDepthLimit()
    {
        var malformed = Resolve([Minimum], [new("APP_MINIMUM", "private-fixture-value")]);
        Assert.Null(malformed.Snapshot);
        Assert.Equal(EnvironmentError(ConfigurationEnvironmentProblem.InvalidValue, MinimumPath), malformed.Error);

        var typed = Resolve([Minimum], [new("APP_MINIMUM", "\"private-fixture-value\"")]);
        Assert.Null(typed.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentValues, null, new(JsonScalarErrorCode.TypeMismatch, MinimumPath)), typed.Error);

        var duplicate = Resolve([Minimum], [new("APP_MINIMUM", "8"), new("APP_MINIMUM", "9")]);
        Assert.Null(duplicate.Snapshot);
        Assert.Equal(EnvironmentError(ConfigurationEnvironmentProblem.DuplicateKey, MinimumPath), duplicate.Error);

        var unknown = Resolve([Minimum], [new("PRIVATE_FIXTURE_KEY", "9")]);
        Assert.Null(unknown.Snapshot);
        Assert.Equal(EnvironmentError(ConfigurationEnvironmentProblem.UnknownKey, "$"), unknown.Error);

        var readFailure = ConfigurationEnvironmentResolver.ResolveProcess(Settings, [Minimum], defaults: Defaults,
            readVariable: _ => throw new IOException("private-fixture-value"));
        Assert.Null(readFailure.Snapshot);
        Assert.Equal(EnvironmentError(ConfigurationEnvironmentProblem.ReadFailed, MinimumPath), readFailure.Error);

        ConfigurationEnvironmentBinding data = new("APP_DATA", "connection", ConfigurationEnvironmentFormat.Json, [0, 3]);
        static string NestedValue(int depth) => new string('[', depth) + "null" + new string(']', depth);
        var atLimit = Resolve([data], [new("APP_DATA", NestedValue(61))]);
        Assert.Null(atLimit.Error);
        Assert.Equal(61, Assert.IsType<JsonFieldValue>(LimitsOf(Assert.IsType<JsonScalarRecord>(atLimit.Snapshot)).ValueAt(3)).Depth);

        var beyondLimit = Resolve([data], [new("APP_DATA", NestedValue(62))]);
        Assert.Null(beyondLimit.Snapshot);
        Assert.Equal(EnvironmentError(ConfigurationEnvironmentProblem.InvalidValue, LimitsPath + "[\"data\"]"), beyondLimit.Error);
    }

    private static JsonScalarRecord LimitsOf(JsonScalarRecord candidate) =>
        Assert.IsType<JsonScalarRecord>(Assert.IsType<JsonScalarRecord>(candidate.ValueAt(0)).ValueAt(0));

    private static (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) Resolve(
        ConfigurationEnvironmentBinding[] bindings, KeyValuePair<string, string>[] values) =>
        ConfigurationEnvironmentResolver.Resolve(Settings, bindings, values, defaults: Defaults);

    private static ConfigurationResolutionError EnvironmentError(ConfigurationEnvironmentProblem problem, string path) =>
        new(ConfigurationLayer.EnvironmentValues, null, null, new(problem, path));
}
