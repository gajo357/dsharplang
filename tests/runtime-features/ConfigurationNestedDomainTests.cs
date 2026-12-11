using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationNestedDomainTests
{
    private static readonly JsonScalarRecordSchema Range = new(
    [
        new("minimum", JsonRecordFieldKind.Integer),
        new("upper.bound", JsonRecordFieldKind.Integer)
    ]);
    private static readonly JsonScalarRecordSchema Connection = new(
    [
        new("limits", JsonRecordFieldKind.NullableRecord, NestedSchema: Range),
        new("credential", JsonRecordFieldKind.String)
    ]);
    private static readonly JsonScalarRecordSchema Settings = new(
    [
        new("connection", JsonRecordFieldKind.Record, NestedSchema: Connection),
        new("profile", JsonRecordFieldKind.String),
        new("replicas", JsonRecordFieldKind.RecordArray, NestedSchema: Range)
    ]);
    private static readonly byte[] Defaults = """
        {"connection":{"limits":{"minimum":2,"upper.bound":5},"credential":"private-fixture-value"},"profile":"active","replicas":[]}
        """u8.ToArray();

    [Fact]
    public void EffectiveNestedRangeReportsOnlyTheDeclaredLeafPath()
    {
        var rejected = ResolveLimits("""{"limits":{"minimum":9}}""");
        Assert.Null(rejected.Snapshot);
        Assert.Equal(DomainError(ConfigurationDomainProblem.Rejected, "$[\"connection\"][\"limits\"][\"upper.bound\"]"),
            rejected.Error);

        var accepted = ResolveLimits("""{"limits":{"minimum":3}}""");
        Assert.Null(accepted.Error);
        var limits = LimitsOf(Assert.IsType<JsonScalarRecord>(accepted.Snapshot));
        Assert.Equal(3, limits.ValueAt(0));
        Assert.Equal(5, limits.ValueAt(1));
    }

    [Fact]
    public void InvalidNestedSelectorsReturnOnlyTheGenericRootFailure()
    {
        ConfigurationDomainRejection[] invalid =
        [
            new(ChildFieldIndices: [0]),
            new(-1, [0]),
            new(0, [-1]),
            new(0, [0, 2]),
            new(0, [0, 1, 0]),
            new(1, [0]),
            new(2, [0])
        ];

        foreach (var rejection in invalid)
        {
            var result = ConfigurationFileResolver.Resolve(Settings, defaults: Defaults, validateDomain: _ => rejection);
            Assert.Null(result.Snapshot);
            Assert.Equal(DomainError(ConfigurationDomainProblem.ValidatorFailed, "$"), result.Error);
        }
    }

    private static (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) ResolveLimits(string value) =>
        ConfigurationEnvironmentResolver.Resolve(Settings,
            [new("APP_CONNECTION", "connection", ConfigurationEnvironmentFormat.Json)],
            [new("APP_CONNECTION", value)], defaults: Defaults, validateDomain: CheckRange);

    private static ConfigurationDomainRejection? CheckRange(JsonScalarRecord candidate)
    {
        var limits = LimitsOf(candidate);
        var minimum = (int)limits.ValueAt(0)!;
        var maximum = (int)limits.ValueAt(1)!;
        return minimum <= maximum ? null : new ConfigurationDomainRejection(0, [0, 1]);
    }

    private static JsonScalarRecord LimitsOf(JsonScalarRecord candidate)
    {
        var connection = (JsonScalarRecord)candidate.ValueAt(0)!;
        return (JsonScalarRecord)connection.ValueAt(0)!;
    }

    private static ConfigurationResolutionError DomainError(ConfigurationDomainProblem problem, string path) =>
        new(null, null, null, DomainError: new(problem, path));
}
