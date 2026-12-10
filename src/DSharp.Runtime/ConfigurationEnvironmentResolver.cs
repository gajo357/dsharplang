using System.Text;

namespace DSharp.Runtime;

internal enum ConfigurationEnvironmentFormat { Text, Json }

internal enum ConfigurationEnvironmentProblem { InvalidBinding, AmbiguousBinding, UnknownKey, DuplicateKey, InvalidValue, ReadFailed }

internal readonly record struct ConfigurationEnvironmentBinding(
    string SourceKey, string FieldName, ConfigurationEnvironmentFormat Format);

internal readonly record struct ConfigurationEnvironmentError(ConfigurationEnvironmentProblem Problem, string Path);

internal static class ConfigurationEnvironmentResolver
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    // The caller supplies only the keys captured for this configuration. An
    // absent key supplies no value, while a present value must decode as chosen.
    internal static (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) Resolve(
        JsonScalarRecordSchema schema, ReadOnlySpan<ConfigurationEnvironmentBinding> bindings,
        IEnumerable<KeyValuePair<string, string>> capturedValues, ConfigurationJsonFile? baseJson = null,
        ConfigurationJsonFile? environmentJson = null, ReadOnlyMemory<byte>? defaults = null,
        Func<JsonScalarRecord, ConfigurationDomainRejection?>? validateDomain = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(capturedValues);
        return ResolveSource(schema, bindings, capturedValues, null, baseJson, environmentJson, defaults, validateDomain);
    }

    internal static (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) ResolveProcess(
        JsonScalarRecordSchema schema, ReadOnlySpan<ConfigurationEnvironmentBinding> bindings,
        ConfigurationJsonFile? baseJson = null, ConfigurationJsonFile? environmentJson = null,
        ReadOnlyMemory<byte>? defaults = null, Func<JsonScalarRecord, ConfigurationDomainRejection?>? validateDomain = null,
        Func<string, string?>? readVariable = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return ResolveSource(schema, bindings, [], readVariable ?? Environment.GetEnvironmentVariable,
            baseJson, environmentJson, defaults, validateDomain);
    }

    private static (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) ResolveSource(
        JsonScalarRecordSchema schema, ReadOnlySpan<ConfigurationEnvironmentBinding> bindings,
        IEnumerable<KeyValuePair<string, string>> capturedValues, Func<string, string?>? processReader,
        ConfigurationJsonFile? baseJson, ConfigurationJsonFile? environmentJson, ReadOnlyMemory<byte>? defaults,
        Func<JsonScalarRecord, ConfigurationDomainRejection?>? validateDomain)
    {
        // Windows process variable names are case-insensitive. Supplied captures
        // use exact keys on all platforms.
        var comparer = processReader is not null && OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var bySourceKey = new Dictionary<string, (int Field, ConfigurationEnvironmentFormat Format)>(comparer);
        var registeredFields = new HashSet<int>();
        foreach (var binding in bindings)
        {
            if (binding.FieldName is null || !schema.TryFind(binding.FieldName, out var field))
                return Reject(ConfigurationEnvironmentProblem.InvalidBinding);
            if (string.IsNullOrEmpty(binding.SourceKey) || !Enum.IsDefined(binding.Format) ||
                (processReader is not null && !IsProcessKey(binding.SourceKey)))
                return Reject(ConfigurationEnvironmentProblem.InvalidBinding, field);
            if (!bySourceKey.TryAdd(binding.SourceKey, (field, binding.Format)) || !registeredFields.Add(field))
                return Reject(ConfigurationEnvironmentProblem.AmbiguousBinding, field);
        }

        if (processReader is not null)
        {
            var values = new List<KeyValuePair<string, string>>();
            foreach (var (key, binding) in bySourceKey)
            {
                string? value;
                try { value = processReader(key); }
                catch (Exception)
                {
                    return Reject(ConfigurationEnvironmentProblem.ReadFailed, binding.Field);
                }
                if (value is not null) values.Add(new(key, value));
            }
            capturedValues = values;
        }

        var fields = new List<KeyValuePair<string, JsonFieldValue>>();
        var capturedFields = new HashSet<int>();
        foreach (var (key, raw) in capturedValues)
        {
            if (key is null || !bySourceKey.TryGetValue(key, out var binding))
                return Reject(ConfigurationEnvironmentProblem.UnknownKey);
            if (!capturedFields.Add(binding.Field))
                return Reject(ConfigurationEnvironmentProblem.DuplicateKey, binding.Field);
            var value = Decode(raw, binding.Format);
            if (value is null)
                return Reject(ConfigurationEnvironmentProblem.InvalidValue, binding.Field);
            fields.Add(new(schema.FieldAt(binding.Field).Name, value));
        }

        var layer = fields.Count == 0 ? (ReadOnlyMemory<byte>?)null : JsonFieldValueCodec.Encode(JsonFieldValue.MapFromBuffer(fields));
        return ConfigurationFileResolver.Resolve(schema, baseJson, environmentJson, defaults, layer, validateDomain);

        (JsonScalarRecord?, ConfigurationResolutionError?) Reject(ConfigurationEnvironmentProblem problem, int? field = null)
        {
            var path = field is { } index ? schema.PathAt(index) : "$";
            return (null, new(ConfigurationLayer.EnvironmentValues, null, null, new(problem, path)));
        }
    }

    private static bool IsProcessKey(string key)
    {
        if (key.AsSpan().IndexOfAny('=', '\0') >= 0) return false;
        try { JsonScalarCodec.ValidateUtf16(key); }
        catch (ArgumentException) { return false; }
        return true;
    }

    private static JsonFieldValue? Decode(string raw, ConfigurationEnvironmentFormat format)
    {
        try
        {
            if (format == ConfigurationEnvironmentFormat.Text) return JsonFieldValue.String(raw);
            var json = JsonFieldValueCodec.Decode(StrictUtf8.GetBytes(raw));
            // The environment layer adds a containing object to an individual value.
            return json.IsSuccess && json.Value.Depth < 64 ? json.Value : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
