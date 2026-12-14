namespace DSharp.Runtime;

internal readonly record struct ConfigurationFileProfile(string Name, ConfigurationJsonFile? EnvironmentJson);

internal enum ConfigurationProfileProblem { InvalidSelection, UnknownSelection, InvalidDeclaration, DuplicateDeclaration }

internal static class ConfigurationProfileResolver
{
    internal static (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) ResolveCaptured(
        JsonScalarRecordSchema schema, string? profileName, ReadOnlySpan<ConfigurationFileProfile> profiles,
        ReadOnlySpan<ConfigurationEnvironmentBinding> bindings, IEnumerable<KeyValuePair<string, string>> capturedValues,
        ConfigurationJsonFile? baseJson, ReadOnlyMemory<byte>? defaults,
        Func<JsonScalarRecord, ConfigurationDomainRejection?>? validateDomain, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(capturedValues);
        var (selected, error) = SelectProfile(profileName, profiles, cancellationToken);
        if (error is not null) return (null, error);
        return ConfigurationEnvironmentResolver.Resolve(schema, bindings, capturedValues, baseJson, selected, defaults,
            validateDomain, cancellationToken);
    }

    internal static (JsonScalarRecord? Snapshot, ConfigurationResolutionError? Error) ResolveProcess(
        JsonScalarRecordSchema schema, string? profileName, ReadOnlySpan<ConfigurationFileProfile> profiles,
        ReadOnlySpan<ConfigurationEnvironmentBinding> bindings, ConfigurationJsonFile? baseJson = null,
        ReadOnlyMemory<byte>? defaults = null, Func<JsonScalarRecord, ConfigurationDomainRejection?>? validateDomain = null,
        Func<string, string?>? readVariable = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var (selected, error) = SelectProfile(profileName, profiles, cancellationToken);
        if (error is not null) return (null, error);
        return ConfigurationEnvironmentResolver.ResolveProcess(schema, bindings, baseJson, selected, defaults,
            validateDomain, readVariable, cancellationToken);
    }

    private static (ConfigurationJsonFile? Selected, ConfigurationResolutionError? Error) SelectProfile(
        string? profileName, ReadOnlySpan<ConfigurationFileProfile> profiles, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(profileName) || !JsonScalarCodec.IsValidUtf16(profileName))
            return Reject(ConfigurationProfileProblem.InvalidSelection);

        var names = new HashSet<string>(StringComparer.Ordinal);
        ConfigurationJsonFile? selected = null;
        foreach (var profile in profiles)
        {
            if (string.IsNullOrWhiteSpace(profile.Name) || !JsonScalarCodec.IsValidUtf16(profile.Name))
                return Reject(ConfigurationProfileProblem.InvalidDeclaration);
            if (!names.Add(profile.Name)) return Reject(ConfigurationProfileProblem.DuplicateDeclaration);
            if (string.Equals(profileName, profile.Name, StringComparison.Ordinal)) selected = profile.EnvironmentJson;
        }
        if (!names.Contains(profileName)) return Reject(ConfigurationProfileProblem.UnknownSelection);
        return (selected, null);

        static (ConfigurationJsonFile?, ConfigurationResolutionError?) Reject(ConfigurationProfileProblem problem) =>
            (null, new(ConfigurationLayer.EnvironmentJson, null, null, ProfileProblem: problem));
    }
}
