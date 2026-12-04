namespace DSharp.Runtime.Http;

// Internal ownership seam only: no body, actor resource or public error contract.
internal sealed class FactoryStatusAttempt
{
    private readonly IHttpClientFactory factory;
    private readonly string name;

    internal FactoryStatusAttempt(IHttpClientFactory factory, IReadOnlyCollection<string> configuredNames, string name)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(configuredNames);
        if (string.IsNullOrWhiteSpace(name) || configuredNames.Count == 0 ||
            configuredNames.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Invalid HTTP client configuration.");
        var names = new HashSet<string>(configuredNames, StringComparer.Ordinal);
        if (names.Count != configuredNames.Count || !names.Contains(name))
            throw new ArgumentException("Invalid HTTP client configuration.");
        this.factory = factory;
        this.name = name;
    }

    internal Task<int> GetStatusAsync(Uri uri, CancellationToken cancellationToken) =>
        GetStatusAsync(uri, Array.Empty<KeyValuePair<string, string>>(), cancellationToken);

    internal async Task<int> GetStatusAsync(Uri uri, IReadOnlyList<KeyValuePair<string, string>> headers, CancellationToken cancellationToken)
    {
        using var request = RequestHeaderBuilder.Create(HttpMethod.Get, uri, headers);
        using var client = factory.CreateClient(name);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        return (int)response.StatusCode;
    }
}
