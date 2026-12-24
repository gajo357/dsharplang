namespace DSharp.Runtime;

// Only trusted runtime adapters can explicitly classify a retryable failure.
internal sealed class TransientActorExecutionException()
    : Exception("The adapter reported a transient actor execution fault.");

// These observations hold an execution classification and normalized diagnostic
// bytes. Origin authentication and actor chains belong to their owning paths.
internal sealed class NormalizedFaultObservation
{
    private readonly byte[] diagnostic;
    private readonly byte[] metadata;

    public NormalizedFaultObservation(string classification, byte[] diagnostic, byte[] metadata)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(classification);
        ArgumentNullException.ThrowIfNull(diagnostic);
        ArgumentNullException.ThrowIfNull(metadata);
        Classification = classification;
        this.diagnostic = (byte[])diagnostic.Clone();
        this.metadata = (byte[])metadata.Clone();
    }

    public string Classification { get; }
    public byte[] Diagnostic => (byte[])diagnostic.Clone();
    public byte[] Metadata => (byte[])metadata.Clone();
}

internal sealed class NormalizedFaultReport
{
    public NormalizedFaultReport(NormalizedFaultObservation? primary,
        IEnumerable<NormalizedFaultObservation> cleanup, Guid? originInvocationId = null)
    {
        ArgumentNullException.ThrowIfNull(cleanup);
        if (originInvocationId == Guid.Empty)
            throw new ArgumentException("A supplied origin must be nonempty.", nameof(originInvocationId));

        // Materialize at construction, before a report can be passed into the
        // store. Caller enumeration never runs under a store transaction.
        var copied = new List<NormalizedFaultObservation>();
        foreach (var observation in cleanup)
        {
            if (observation is null)
                throw new ArgumentException("Cleanup observations cannot contain null.", nameof(cleanup));
            copied.Add(observation);
        }
        if (primary is null && copied.Count == 0)
            throw new ArgumentException("At least one fault observation is required.", nameof(cleanup));
        Primary = primary;
        Cleanup = Array.AsReadOnly(copied.ToArray());
        OriginInvocationId = originInvocationId;
    }

    public NormalizedFaultObservation? Primary { get; }
    public IReadOnlyList<NormalizedFaultObservation> Cleanup { get; }
    public Guid? OriginInvocationId { get; }

    internal bool IsTransientExecution => Cleanup.Count == 0 && Primary?.Classification is "transient_setup" or "transient_handle";

    internal static NormalizedFaultReport FromAttempt<TResult>(AttemptObservation<TResult> attempt, Guid? originInvocationId)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        // Persist approved stage classifications and omit exception text, data and stacks.
        NormalizedFaultObservation? primary = attempt.SetupException is { } setup
            ? new(setup is TransientActorExecutionException ? "transient_setup" : "setup", [], [])
            : attempt.HandleException is { } handle
                ? new(handle is TransientActorExecutionException ? "transient_handle" : "handle", [], []) : null;
        return new(primary, attempt.CleanupException is not null ? [new("cleanup", [], [])] : [], originInvocationId);
    }
}
