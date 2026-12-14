using System.Collections.Immutable;

namespace DSharp.Runtime;

internal readonly record struct ConfigurationJsonFile(string Path, bool Required, int? MaximumBytes = null);

internal enum ConfigurationFileProblem { InvalidPath, Missing, AccessDenied, ReadFailed, InvalidSizeLimit, SizeLimitExceeded }

internal readonly record struct ConfigurationDomainRejection(int? FieldIndex = null,
    ImmutableArray<int> ChildFieldIndices = default);
internal enum ConfigurationDomainProblem { Rejected, ValidatorFailed }
internal readonly record struct ConfigurationDomainError(ConfigurationDomainProblem Problem, string Path);

internal readonly record struct ConfigurationResolutionError(
    ConfigurationLayer? Layer, ConfigurationFileProblem? FileProblem, JsonScalarError? BindingError,
    ConfigurationEnvironmentError? EnvironmentError = null, ConfigurationDomainError? DomainError = null,
    ConfigurationProfileProblem? ProfileProblem = null);

internal static class ConfigurationFileResolver
{
    // File selection and authorization belong to the caller. A null descriptor
    // omits the layer, and the mapped environment values are already JSON.
    internal static (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) Resolve(
        JsonScalarRecordSchema schema, ConfigurationJsonFile? baseJson = null, ConfigurationJsonFile? environmentJson = null,
        ReadOnlyMemory<byte>? defaults = null, ReadOnlyMemory<byte>? environmentValues = null,
        Func<JsonScalarRecord, ConfigurationDomainRejection?>? validateDomain = null, CancellationToken cancellationToken = default) =>
        ResolveWithEnvironment(schema, baseJson, environmentJson, defaults, () => (environmentValues, null), validateDomain, cancellationToken);

    internal static (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) ResolveWithEnvironment(
        JsonScalarRecordSchema schema, ConfigurationJsonFile? baseJson, ConfigurationJsonFile? environmentJson,
        ReadOnlyMemory<byte>? defaults, Func<(ReadOnlyMemory<byte>? Values, ConfigurationResolutionError? Error)> readEnvironment,
        Func<JsonScalarRecord, ConfigurationDomainRejection?>? validateDomain, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        cancellationToken.ThrowIfCancellationRequested();
        var invalidDeclaration = ValidateDeclarations(baseJson, environmentJson);
        if (invalidDeclaration is not null) return (null, invalidDeclaration);

        var layers = new ConfigurationLayerResolver(schema);
        var failure = Apply(defaults, ConfigurationLayer.Defaults) ??
            ReadLayer(baseJson, ConfigurationLayer.BaseJson) ??
            ReadLayer(environmentJson, ConfigurationLayer.EnvironmentJson);
        if (failure is not null) return (null, failure);

        var (values, environmentFailure) = readEnvironment();
        cancellationToken.ThrowIfCancellationRequested();
        failure = environmentFailure ?? Apply(values, ConfigurationLayer.EnvironmentValues);
        if (failure is not null) return (null, failure);

        var binding = layers.Finish();
        cancellationToken.ThrowIfCancellationRequested();
        if (!binding.IsSuccess) return (null, new ConfigurationResolutionError(null, null, binding.Error));
        return validateDomain is null ? (binding.Value, null) : ValidateDomain(binding.Value, validateDomain, cancellationToken);

        ConfigurationResolutionError? ReadLayer(ConfigurationJsonFile? file, ConfigurationLayer layer)
        {
            var error = Read(file, layer, cancellationToken, out var bytes);
            cancellationToken.ThrowIfCancellationRequested();
            return error ?? Apply(bytes, layer);
        }

        ConfigurationResolutionError? Apply(ReadOnlyMemory<byte>? bytes, ConfigurationLayer layer)
        {
            var error = layers.Apply(bytes);
            cancellationToken.ThrowIfCancellationRequested();
            return error is null ? null : new(layer, null, error);
        }
    }

    private static (JsonScalarRecord?, ConfigurationResolutionError?) ValidateDomain(JsonScalarRecord candidate,
        Func<JsonScalarRecord, ConfigurationDomainRejection?> validate, CancellationToken cancellationToken)
    {
        ConfigurationDomainRejection? rejection;
        try { rejection = validate(candidate); }
        catch (Exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Caller exceptions can contain settings values and stay out of diagnostics.
            return DomainFailure(ConfigurationDomainProblem.ValidatorFailed);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (rejection is null) return (candidate, null);
        var path = ResolveDomainPath(candidate.Schema, rejection.Value);
        return path is null
            ? DomainFailure(ConfigurationDomainProblem.ValidatorFailed)
            : DomainFailure(ConfigurationDomainProblem.Rejected, path);
    }

    private static string? ResolveDomainPath(JsonScalarRecordSchema schema, ConfigurationDomainRejection rejection)
    {
        var childIndices = rejection.ChildFieldIndices.AsSpan();
        if (rejection.FieldIndex is not { } index) return childIndices.IsEmpty ? "$" : null;
        if ((uint)index >= (uint)schema.Count) return null;

        var path = schema.PathAt(index);
        foreach (var childIndex in childIndices)
        {
            var field = schema.FieldAt(index);
            if (field.Kind is not (JsonRecordFieldKind.Record or JsonRecordFieldKind.NullableRecord)) return null;
            schema = field.NestedSchema!;
            if ((uint)childIndex >= (uint)schema.Count) return null;
            index = childIndex;
            path += schema.PathAt(index)[1..];
        }
        return path;
    }

    private static (JsonScalarRecord?, ConfigurationResolutionError?) DomainFailure(ConfigurationDomainProblem problem, string path = "$") =>
        (null, new ConfigurationResolutionError(null, null, null, DomainError: new(problem, path)));

    private static ConfigurationResolutionError? ValidateDeclarations(ConfigurationJsonFile? baseJson,
        ConfigurationJsonFile? environmentJson) =>
        ValidateDeclaration(baseJson, ConfigurationLayer.BaseJson) ??
        ValidateDeclaration(environmentJson, ConfigurationLayer.EnvironmentJson);

    private static ConfigurationResolutionError? ValidateDeclaration(ConfigurationJsonFile? input, ConfigurationLayer layer)
    {
        if (input is not { } file) return null;
        if (string.IsNullOrWhiteSpace(file.Path) || file.Path.Contains('\0') ||
            !JsonScalarCodec.IsValidUtf16(file.Path) || !Path.IsPathFullyQualified(file.Path) ||
            Path.GetFileName(file.Path) is "" or "." or "..")
            return new(layer, ConfigurationFileProblem.InvalidPath, null);
        return file.MaximumBytes is <= 0 ? new(layer, ConfigurationFileProblem.InvalidSizeLimit, null) : null;
    }

    private static ConfigurationResolutionError? Read(ConfigurationJsonFile? input, ConfigurationLayer layer,
        CancellationToken cancellationToken, out ReadOnlyMemory<byte>? bytes)
    {
        bytes = null;
        if (input is not { } file) return null;
        try
        {
            byte[] content;
            if (file.MaximumBytes is null && !cancellationToken.CanBeCanceled)
            {
                content = File.ReadAllBytes(file.Path);
            }
            else
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var stream = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1);
                var read = file.MaximumBytes is { } limit ? ReadBounded(stream, limit, cancellationToken) :
                    ReadUnbounded(stream, cancellationToken);
                if (read is null) return new(layer, ConfigurationFileProblem.SizeLimitExceeded, null);
                content = read;
            }

            // Count every on-disk byte before skipping the optional UTF-8 file marker.
            var preamble = "\uFEFF"u8;
            bytes = content.AsMemory(content.AsSpan().StartsWith(preamble) ? preamble.Length : 0);
            return null;
        }
        catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            var problem = CheckMissingFileParent(file.Path, cancellationToken);
            if (problem is { } invalidParent) return new(layer, invalidParent, null);
            return file.Required ? new(layer, ConfigurationFileProblem.Missing, null) : null;
        }
        catch (UnauthorizedAccessException)
        {
            return new(layer, ConfigurationFileProblem.AccessDenied, null);
        }
        catch (IOException)
        {
            return new(layer, ConfigurationFileProblem.ReadFailed, null);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException)
        {
            return new(layer, ConfigurationFileProblem.InvalidPath, null);
        }
    }

    private static ConfigurationFileProblem? CheckMissingFileParent(string path, CancellationToken cancellationToken)
    {
        // A file in the directory chain and a genuinely absent directory can
        // both surface as DirectoryNotFoundException.
        for (var parent = Path.GetDirectoryName(Path.GetFullPath(path)); parent is not null;
            parent = Path.GetDirectoryName(parent))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var attributes = File.GetAttributes(parent);
                if (attributes.HasFlag(FileAttributes.Directory)) return null;
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    if (File.ResolveLinkTarget(parent, returnFinalTarget: true) is not { } target) return null;
                    if (File.GetAttributes(target.FullName).HasFlag(FileAttributes.Directory)) return null;
                }
                return ConfigurationFileProblem.InvalidPath;
            }
            catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                // Inspect the next ancestor when this component is absent.
            }
            catch (UnauthorizedAccessException) { return ConfigurationFileProblem.AccessDenied; }
            catch (IOException) { return ConfigurationFileProblem.ReadFailed; }
        }
        return null;
    }

    internal static byte[]? ReadBounded(Stream stream, int limit, CancellationToken cancellationToken) =>
        ReadChunks(stream, limit, cancellationToken);

    internal static byte[] ReadUnbounded(Stream stream, CancellationToken cancellationToken) =>
        ReadChunks(stream, null, cancellationToken)!;

    private static byte[]? ReadChunks(Stream stream, int? limit, CancellationToken cancellationToken)
    {
        Span<byte> chunk = stackalloc byte[4096];
        using var content = new MemoryStream(Math.Min(limit ?? chunk.Length, chunk.Length));
        var remaining = limit;
        while (remaining is null or > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = stream.Read(chunk[..Math.Min(remaining ?? chunk.Length, chunk.Length)]);
            cancellationToken.ThrowIfCancellationRequested();
            if (read == 0) break;
            content.Write(chunk[..read]);
            remaining -= read;
        }

        // One probe distinguishes EOF at the limit from an oversized source.
        if (remaining == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hasMore = stream.ReadByte() != -1;
            cancellationToken.ThrowIfCancellationRequested();
            if (hasMore) return null;
        }
        return content.ToArray();
    }
}
