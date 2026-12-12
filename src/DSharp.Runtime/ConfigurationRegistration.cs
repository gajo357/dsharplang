namespace DSharp.Runtime;

internal sealed class ConfigurationRegistration
{
    private readonly JsonScalarRecordSchema schema;
    private readonly ConfigurationFileProfile[] profiles;
    private readonly ConfigurationEnvironmentBinding[] bindings;
    private readonly ConfigurationJsonFile? baseJson;
    private readonly ReadOnlyMemory<byte>? defaults;
    private readonly Func<JsonScalarRecord, ConfigurationDomainRejection?>? validateDomain;

    internal ConfigurationRegistration(JsonScalarRecordSchema schema, ReadOnlySpan<ConfigurationFileProfile> profiles,
        ReadOnlySpan<ConfigurationEnvironmentBinding> bindings, ConfigurationJsonFile? baseJson = null,
        ReadOnlyMemory<byte>? defaults = null, Func<JsonScalarRecord, ConfigurationDomainRejection?>? validateDomain = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        this.schema = schema;
        this.profiles = profiles.ToArray();
        this.bindings = bindings.ToArray();
        this.baseJson = baseJson;
        if (defaults is { } bytes) this.defaults = bytes.ToArray();
        this.validateDomain = validateDomain;
    }

    internal (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) ResolveCaptured(
        string? profileName, IEnumerable<KeyValuePair<string, string>> capturedValues, CancellationToken cancellationToken = default) =>
        ConfigurationProfileResolver.ResolveCaptured(schema, profileName, profiles, bindings, capturedValues, baseJson, defaults,
            validateDomain, cancellationToken);

    internal (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) ResolveProcess(
        string? profileName, Func<string, string?>? readVariable = null, CancellationToken cancellationToken = default) =>
        ConfigurationProfileResolver.ResolveProcess(schema, profileName, profiles, bindings, baseJson, defaults,
            validateDomain, readVariable, cancellationToken);
}
