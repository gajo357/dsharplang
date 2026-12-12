namespace DSharp.Runtime;

internal enum ConfigurationLayer { Defaults, BaseJson, EnvironmentJson, EnvironmentValues }

internal static class ConfigurationLayerResolver
{
    // Source selection and environment-key mapping belong to the caller. A null
    // input slot is absent and present bytes must decode to a configuration object.
    internal static (JsonScalarResult<JsonScalarRecord> Binding, ConfigurationLayer? RejectedLayer) Resolve(
        JsonScalarRecordSchema schema, ReadOnlyMemory<byte>? defaults = null, ReadOnlyMemory<byte>? baseJson = null,
        ReadOnlyMemory<byte>? environmentJson = null, ReadOnlyMemory<byte>? environmentValues = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        (ConfigurationLayer Layer, ReadOnlyMemory<byte>? Input)[] sources =
        [
            (ConfigurationLayer.Defaults, defaults),
            (ConfigurationLayer.BaseJson, baseJson),
            (ConfigurationLayer.EnvironmentJson, environmentJson),
            (ConfigurationLayer.EnvironmentValues, environmentValues)
        ];
        var fields = new Dictionary<string, JsonFieldValue>(StringComparer.Ordinal);
        foreach (var (layer, input) in sources)
        {
            if (input is not { } bytes) continue;
            var decoded = JsonFieldValueCodec.Decode(bytes);
            var error = decoded.IsSuccess ? Overlay(fields, schema, decoded.Value, "$") : decoded.Error;
            if (error is { } rejected)
                return (JsonScalarResult<JsonScalarRecord>.Failure(rejected.Code, rejected.Path), layer);
        }

        // Decode the effective values once, after all layers have been checked.
        var merged = JsonFieldValueCodec.Encode(JsonFieldValue.MapFromBuffer([.. fields]));
        return (JsonScalarRecordCodec.Decode(schema, merged), null);
    }

    // A single override has the same shape rules as a layer. Required fields
    // are checked only after all layers have been merged.
    internal static JsonScalarError? ValidateOverride(JsonScalarRecordSchema parent,
        string name, JsonFieldValue value, string parentPath) =>
        Overlay(new(StringComparer.Ordinal), parent, JsonFieldValue.MapFromBuffer([new(name, value)]), parentPath);

    private static JsonScalarError? Overlay(Dictionary<string, JsonFieldValue> fields,
        JsonScalarRecordSchema schema, JsonFieldValue source, string path)
    {
        if (source.Kind != JsonFieldValueKind.Map) return new(JsonScalarErrorCode.TypeMismatch, path);

        for (var i = 0; i < source.MapCount; i++)
        {
            var (name, value) = source.MapAt(i);
            if (!schema.TryFind(name, out var index)) return new(JsonScalarErrorCode.UnknownField, path);
            var field = schema.FieldAt(index);
            if ((field.Kind is JsonRecordFieldKind.Record or JsonRecordFieldKind.NullableRecord) &&
                !(field.Kind == JsonRecordFieldKind.NullableRecord && value.Kind == JsonFieldValueKind.Null))
            {
                var children = new Dictionary<string, JsonFieldValue>(StringComparer.Ordinal);
                if (fields.TryGetValue(name, out var previous) && previous.Kind == JsonFieldValueKind.Map)
                {
                    for (var j = 0; j < previous.MapCount; j++)
                    {
                        var entry = previous.MapAt(j);
                        children.Add(entry.Key, entry.Value);
                    }
                }
                var error = Overlay(children, field.NestedSchema!, value, path + schema.PathAt(index)[1..]);
                if (error is not null) return error;
                value = JsonFieldValue.MapFromBuffer([.. children]);
            }
            else
            {
                // A malformed present value is an error even when a later layer
                // would replace it. The existing decoder checks the field shape.
                var singleField = new JsonScalarRecordSchema([field]);
                var input = JsonFieldValue.Map([new(name, value)]);
                var validation = JsonScalarRecordCodec.Decode(singleField, JsonFieldValueCodec.Encode(input));
                if (validation.Error is { } error)
                    return new(error.Code, path + error.Path[1..]);
            }
            fields[name] = value;
        }

        return null;
    }
}
