namespace DSharp.Runtime.Http;

internal enum AttemptCancellation { None, Owner, Deadline }
internal readonly record struct TimedStatusOutcome(int? Status, AttemptCancellation Cancellation);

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

    // Internal observation only; no public error or timeout representation.
    internal async Task<TimedStatusOutcome> GetStatusWithinAsync(Uri uri, IReadOnlyList<KeyValuePair<string, string>> headers,
        TimeSpan deadline, TimeProvider timeProvider, CancellationToken owner)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(deadline, TimeSpan.Zero);
        using var timeout = new CancellationTokenSource(deadline, timeProvider);
        using var combined = CancellationTokenSource.CreateLinkedTokenSource(owner, timeout.Token);
        using var request = RequestHeaderBuilder.Create(HttpMethod.Get, uri, headers);
        using var client = factory.CreateClient(name);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, combined.Token).ConfigureAwait(false);
            return new((int)response.StatusCode, AttemptCancellation.None);
        }
        catch (OperationCanceledException error)
        {
            var cause = ClassifyCancellation(error, owner, timeout.Token, combined.Token);
            if (cause == AttemptCancellation.None) throw;
            return new(null, cause);
        }
    }

    // HttpClient can wrap a handler's unrelated cancellation with its own token.
    // Only the innermost cancellation token can establish provenance here.
    internal static AttemptCancellation ClassifyCancellation(OperationCanceledException error,
        CancellationToken owner, CancellationToken deadline, CancellationToken combined)
    {
        while (error.InnerException is OperationCanceledException inner) error = inner;
        if (error.InnerException is not null) return AttemptCancellation.None;
        var token = error.CancellationToken;
        var proven = (owner.IsCancellationRequested && token == owner) ||
            (deadline.IsCancellationRequested && token == deadline) ||
            (combined.IsCancellationRequested && token == combined);
        if (!proven) return AttemptCancellation.None;
        if (owner.IsCancellationRequested) return AttemptCancellation.Owner;
        return deadline.IsCancellationRequested ? AttemptCancellation.Deadline : AttemptCancellation.None;
    }
}
