using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationLayerTests
{
    private static readonly JsonScalarRecordSchema Endpoint = new(
        [new("host", JsonRecordFieldKind.String), new("port", JsonRecordFieldKind.Integer)]);

    private static readonly JsonScalarRecordSchema Settings = new(
    [
        new("workers", JsonRecordFieldKind.Integer),
        new("endpoint", JsonRecordFieldKind.NullableRecord, NestedSchema: Endpoint),
        new("limits", JsonRecordFieldKind.IntegerArray),
        new("enabled", JsonRecordFieldKind.NullableBoolean, Optional: true)
    ]);

    [Fact]
    public void LayersBuildOneTypedSnapshot()
    {
        var defaults = """{"workers":1,"endpoint":{"host":"default","port":80},"limits":[1,2],"enabled":true}"""u8.ToArray();
        var baseJson = """{"workers":2,"endpoint":{"host":"base"},"limits":[3,4]}"""u8.ToArray();
        var environmentJson = """{"workers":3,"endpoint":{"port":443},"limits":[5]}"""u8.ToArray();
        var environmentValues = """{"workers":4,"enabled":null}"""u8.ToArray();

        var (binding, rejectedLayer) = ConfigurationLayerResolver.Resolve(Settings, defaults, baseJson, environmentJson, environmentValues);
        foreach (var source in new[] { defaults, baseJson, environmentJson, environmentValues }) Array.Clear(source);

        Assert.Null(rejectedLayer);
        Assert.True(binding.IsSuccess);
        Assert.Equal(4, binding.Value.ValueAt(0));
        var endpoint = Assert.IsType<JsonScalarRecord>(binding.Value.ValueAt(1));
        Assert.Equal("base", endpoint.ValueAt(0));
        Assert.Equal(443, endpoint.ValueAt(1));
        var limits = Assert.IsType<JsonRecordScalarArray>(binding.Value.ValueAt(2));
        Assert.Equal(1, limits.Count);
        Assert.Equal(5, limits.At(0));
        Assert.True(binding.Value.IsPresent(3));
        Assert.Null(binding.Value.ValueAt(3));
    }

    [Fact]
    public void MissingKeysPreserveLowerValuesAndExplicitNullResetsNestedData()
    {
        var defaults = """{"workers":1,"endpoint":{"host":"default","port":80},"limits":[1]}"""u8.ToArray();
        var baseJson = """{"endpoint":null,"limits":[]}"""u8.ToArray();
        var retained = ConfigurationLayerResolver.Resolve(Settings, defaults, baseJson);
        Assert.True(retained.Binding.IsSuccess);
        Assert.Equal(1, retained.Binding.Value.ValueAt(0));
        Assert.Null(retained.Binding.Value.ValueAt(1));
        Assert.Equal(0, Assert.IsType<JsonRecordScalarArray>(retained.Binding.Value.ValueAt(2)).Count);
        Assert.False(retained.Binding.Value.IsPresent(3));

        var partial = """{"endpoint":{"port":443}}"""u8.ToArray();
        var incomplete = ConfigurationLayerResolver.Resolve(Settings, defaults, baseJson, partial);
        Assert.Equal(new(JsonScalarErrorCode.MissingField, "$[\"endpoint\"][\"host\"]"), incomplete.Binding.Error);
        Assert.Null(incomplete.RejectedLayer);
    }

    [Fact]
    public void InvalidInputFailsWithoutDisclosingValuesOrFallingBack()
    {
        var defaults = """{"workers":1,"endpoint":null,"limits":[1]}"""u8.ToArray();
        var laterValid = """{"workers":3,"endpoint":null}"""u8.ToArray();
        (byte[] Input, JsonScalarErrorCode Code, string Path)[] cases =
        [
            ([], JsonScalarErrorCode.InvalidJson, "$"),
            ("""{"workers":"""u8.ToArray(), JsonScalarErrorCode.InvalidJson, "$"),
            ("""{"workers":1,"workers":"secret"}"""u8.ToArray(), JsonScalarErrorCode.DuplicateField, "$[1]"),
            ("""{"workers":"secret-value"}"""u8.ToArray(), JsonScalarErrorCode.TypeMismatch, "$[\"workers\"]"),
            ("""{"secret-name":"secret-value"}"""u8.ToArray(), JsonScalarErrorCode.UnknownField, "$"),
            ("""{"endpoint":{"secret-name":"secret-value"}}"""u8.ToArray(), JsonScalarErrorCode.UnknownField, "$[\"endpoint\"]"),
            ("""{"endpoint":"secret-value"}"""u8.ToArray(), JsonScalarErrorCode.TypeMismatch, "$[\"endpoint\"]"),
            ("null"u8.ToArray(), JsonScalarErrorCode.TypeMismatch, "$")
        ];
        foreach (var (input, code, path) in cases)
        {
            var rejected = ConfigurationLayerResolver.Resolve(Settings, defaults, input, laterValid);
            Assert.Equal(ConfigurationLayer.BaseJson, rejected.RejectedLayer);
            Assert.Equal(new(code, path), rejected.Binding.Error);
        }

        var invalidOverride = """{"workers":"secret-value"}"""u8.ToArray();
        var final = ConfigurationLayerResolver.Resolve(Settings, defaults, environmentValues: invalidOverride);
        Assert.False(final.Binding.IsSuccess);
        Assert.Equal(ConfigurationLayer.EnvironmentValues, final.RejectedLayer);
        Assert.Equal(new(JsonScalarErrorCode.TypeMismatch, "$[\"workers\"]"), final.Binding.Error);
    }
}
