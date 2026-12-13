using System.Collections.Immutable;
using System.Text;

namespace DSharp.Runtime;

internal enum ConfigurationEnvironmentFormat { Text, Json }

internal enum ConfigurationEnvironmentProblem { InvalidBinding, AmbiguousBinding, UnknownKey, DuplicateKey, InvalidValue, ReadFailed }

internal readonly record struct ConfigurationEnvironmentBinding(
    string SourceKey, string FieldName, ConfigurationEnvironmentFormat Format,
    ImmutableArray<int> ChildFieldIndices = default);

internal readonly record struct ConfigurationEnvironmentError(ConfigurationEnvironmentProblem Problem, string Path);

internal static class ConfigurationEnvironmentResolver
{
    private const int MaximumJsonDepth = 64;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private sealed record BindingTarget(string[] Names, string[] Paths, ConfigurationEnvironmentFormat Format,
        JsonScalarRecordSchema ParentSchema, JsonRecordFieldKind Kind)
    {
        internal string Path => Paths[^1];
        internal string ParentPath => Paths.Length == 1 ? "$" : Paths[^2];
        internal bool AcceptsLiteralText => Kind is JsonRecordFieldKind.String or JsonRecordFieldKind.NullableString or
            JsonRecordFieldKind.FieldValue or JsonRecordFieldKind.NullableFieldValue;
    }

    // The caller supplies only the keys captured for this configuration. An
    // absent key supplies no value, while a present value must decode as chosen.
    internal static (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) Resolve(
        JsonScalarRecordSchema schema, ReadOnlySpan<ConfigurationEnvironmentBinding> bindings,
        IEnumerable<KeyValuePair<string, string>> capturedValues, ConfigurationJsonFile? baseJson = null,
        ConfigurationJsonFile? environmentJson = null, ReadOnlyMemory<byte>? defaults = null,
        Func<JsonScalarRecord, ConfigurationDomainRejection?>? validateDomain = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(capturedValues);
        return ResolveSource(schema, bindings, capturedValues, null, baseJson, environmentJson, defaults, validateDomain, cancellationToken);
    }

    internal static (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) ResolveProcess(
        JsonScalarRecordSchema schema, ReadOnlySpan<ConfigurationEnvironmentBinding> bindings,
        ConfigurationJsonFile? baseJson = null, ConfigurationJsonFile? environmentJson = null,
        ReadOnlyMemory<byte>? defaults = null, Func<JsonScalarRecord, ConfigurationDomainRejection?>? validateDomain = null,
        Func<string, string?>? readVariable = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return ResolveSource(schema, bindings, [], readVariable ?? Environment.GetEnvironmentVariable,
            baseJson, environmentJson, defaults, validateDomain, cancellationToken);
    }

    private static (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) ResolveSource(
        JsonScalarRecordSchema schema, ReadOnlySpan<ConfigurationEnvironmentBinding> bindings,
        IEnumerable<KeyValuePair<string, string>> capturedValues, Func<string, string?>? processReader,
        ConfigurationJsonFile? baseJson, ConfigurationJsonFile? environmentJson, ReadOnlyMemory<byte>? defaults,
        Func<JsonScalarRecord, ConfigurationDomainRejection?>? validateDomain, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Windows process variable names are case-insensitive. Supplied captures
        // use exact keys on all platforms.
        var comparer = processReader is not null && OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var bySourceKey = new Dictionary<string, BindingTarget>(comparer);
        var registeredPaths = new HashSet<string>(StringComparer.Ordinal);
        var ancestorPaths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var binding in bindings)
        {
            var target = ResolveTarget(schema, binding);
            if (target is null)
                return Reject(ConfigurationEnvironmentProblem.InvalidBinding);
            if (string.IsNullOrEmpty(binding.SourceKey) || !Enum.IsDefined(binding.Format) ||
                (binding.Format == ConfigurationEnvironmentFormat.Text && !target.AcceptsLiteralText) ||
                (processReader is not null && !IsProcessKey(binding.SourceKey)))
                return Reject(ConfigurationEnvironmentProblem.InvalidBinding, target.Path);
            if (!bySourceKey.TryAdd(binding.SourceKey, target) || ancestorPaths.Contains(target.Path) ||
                !registeredPaths.Add(target.Path))
                return Reject(ConfigurationEnvironmentProblem.AmbiguousBinding, target.Path);

            foreach (var ancestor in target.Paths.AsSpan(..^1))
            {
                if (registeredPaths.Contains(ancestor))
                    return Reject(ConfigurationEnvironmentProblem.AmbiguousBinding, target.Path);
                ancestorPaths.Add(ancestor);
            }
        }

        return ConfigurationFileResolver.ResolveWithEnvironment(schema, baseJson, environmentJson, defaults,
            () => CaptureEnvironment(bySourceKey, capturedValues, processReader, cancellationToken), validateDomain, cancellationToken);

        static (JsonScalarRecord?, ConfigurationResolutionError?) Reject(ConfigurationEnvironmentProblem problem, string path = "$") =>
            (null, EnvironmentFailure(problem, path));
    }

    private static (ReadOnlyMemory<byte>? Values, ConfigurationResolutionError? Error) CaptureEnvironment(
        Dictionary<string, BindingTarget> bySourceKey, IEnumerable<KeyValuePair<string, string>> capturedValues,
        Func<string, string?>? processReader, CancellationToken cancellationToken)
    {
        var fields = new CapturedFields();
        var capturedPaths = new HashSet<string>(StringComparer.Ordinal);
        ConfigurationResolutionError? failure = null;
        if (processReader is not null)
        {
            foreach (var (key, binding) in bySourceKey)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string? value;
                try { value = processReader(key); }
                catch (Exception)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return (null, EnvironmentFailure(ConfigurationEnvironmentProblem.ReadFailed, binding.Path));
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (value is null) continue;
                failure = CaptureValue(value, binding);
                if (failure is not null) break;
            }
        }
        else
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var capture = capturedValues.GetEnumerator();
                failure = CaptureFields(capture);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // A disposal fault must preserve a diagnosed input error. Enumerator exceptions can contain sensitive data.
                cancellationToken.ThrowIfCancellationRequested();
                return (null, failure ?? EnvironmentFailure(ConfigurationEnvironmentProblem.ReadFailed));
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (failure is not null) return (null, failure);

        var layer = capturedPaths.Count == 0 ? (ReadOnlyMemory<byte>?)null : JsonFieldValueCodec.Encode(fields.ToValue());
        return (layer, null);

        ConfigurationResolutionError? CaptureFields(IEnumerator<KeyValuePair<string, string>> capture)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var available = capture.MoveNext();
                cancellationToken.ThrowIfCancellationRequested();
                if (!available) return null;

                var (key, raw) = capture.Current;
                cancellationToken.ThrowIfCancellationRequested();
                if (key is null || !bySourceKey.TryGetValue(key, out var binding))
                    return EnvironmentFailure(ConfigurationEnvironmentProblem.UnknownKey);
                var invalid = CaptureValue(raw, binding);
                if (invalid is not null) return invalid;
            }
        }

        ConfigurationResolutionError? CaptureValue(string raw, BindingTarget binding)
        {
            if (!capturedPaths.Add(binding.Path))
                return EnvironmentFailure(ConfigurationEnvironmentProblem.DuplicateKey, binding.Path);
            var value = Decode(raw, binding.Format, binding.Names.Length);
            if (value is null)
                return EnvironmentFailure(ConfigurationEnvironmentProblem.InvalidValue, binding.Path);
            if (ConfigurationLayerResolver.ValidateOverride(
                binding.ParentSchema, binding.Names[^1], value, binding.ParentPath) is { } error)
                return new(ConfigurationLayer.EnvironmentValues, null, error);
            fields.Add(binding.Names, value);
            return null;
        }
    }

    private static ConfigurationResolutionError EnvironmentFailure(ConfigurationEnvironmentProblem problem, string path = "$") =>
        new(ConfigurationLayer.EnvironmentValues, null, null, new(problem, path));

    private static BindingTarget? ResolveTarget(JsonScalarRecordSchema schema, ConfigurationEnvironmentBinding binding)
    {
        if (binding.FieldName is null || !schema.TryFind(binding.FieldName, out var index)) return null;
        var childIndices = binding.ChildFieldIndices.AsSpan();
        if (childIndices.Length >= MaximumJsonDepth) return null;

        var names = new string[childIndices.Length + 1];
        var paths = new string[names.Length];
        var path = "$";
        for (var depth = 0; depth < names.Length; depth++)
        {
            if ((uint)index >= (uint)schema.Count) return null;
            var field = schema.FieldAt(index);
            names[depth] = field.Name;
            path += schema.PathAt(index)[1..];
            paths[depth] = path;
            if (depth == childIndices.Length) break;
            if (field.Kind is not (JsonRecordFieldKind.Record or JsonRecordFieldKind.NullableRecord)) return null;
            schema = field.NestedSchema!;
            index = childIndices[depth];
        }
        return new(names, paths, binding.Format, schema, schema.FieldAt(index).Kind);
    }

    private sealed class CapturedFields
    {
        private readonly Dictionary<string, CapturedFields> children = new(StringComparer.Ordinal);
        private JsonFieldValue? value;

        internal void Add(ReadOnlySpan<string> names, JsonFieldValue fieldValue)
        {
            var node = this;
            foreach (var name in names)
            {
                if (!node.children.TryGetValue(name, out var child))
                {
                    child = new();
                    node.children.Add(name, child);
                }
                node = child;
            }
            node.value = fieldValue;
        }

        internal JsonFieldValue ToValue()
        {
            if (value is not null) return value;
            var fields = new List<KeyValuePair<string, JsonFieldValue>>(children.Count);
            foreach (var (name, child) in children) fields.Add(new(name, child.ToValue()));
            return JsonFieldValue.MapFromBuffer(fields);
        }
    }

    private static bool IsProcessKey(string key)
    {
        if (key.AsSpan().IndexOfAny('=', '\0') >= 0) return false;
        try { JsonScalarCodec.ValidateUtf16(key); }
        catch (ArgumentException) { return false; }
        return true;
    }

    private static JsonFieldValue? Decode(string raw, ConfigurationEnvironmentFormat format, int containingObjects)
    {
        try
        {
            if (format == ConfigurationEnvironmentFormat.Text) return JsonFieldValue.String(raw);
            var json = JsonFieldValueCodec.Decode(StrictUtf8.GetBytes(raw));
            return json.IsSuccess && json.Value.Depth <= MaximumJsonDepth - containingObjects ? json.Value : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
