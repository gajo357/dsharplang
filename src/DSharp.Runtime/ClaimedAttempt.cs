namespace DSharp.Runtime;

// A single-use view of a successful volatile claim snapshot. It does not
// establish that the owner is still current or prevent copies of the snapshot.
internal sealed class ClaimedAttempt
{
    private readonly TargetedRecord invocation;
    private readonly AttemptInvocationContext context;
    private int started;

    // This is a snapshot identity, not evidence of current lease ownership.
    internal string SelectedImplementation => invocation.SelectedImplementation;

    internal ClaimedAttempt(AttemptTransitionResult claim)
    {
        ArgumentNullException.ThrowIfNull(claim);
        var ownership = claim.Ownership;
        if (claim.Status != AttemptTransitionStatus.Applied || ownership is null ||
            ownership.State != TargetedAttemptState.Running || ownership.AttemptId is null || ownership.AttemptId == Guid.Empty ||
            ownership.Token is null || ownership.Token == Guid.Empty || ownership.LeaseUntil is null ||
            ownership.Invocation is null || string.IsNullOrWhiteSpace(ownership.Invocation.SelectedImplementation))
            throw new ArgumentException("A complete successful claim is required.", nameof(claim));
        invocation = ownership.Invocation;
        context = new AttemptInvocationContext(invocation.Request.ApplicationId, invocation.InvocationId,
            ownership.AttemptId.Value, invocation.Request.RequestedTarget, invocation.SelectedImplementation,
            invocation.Request.ParentInvocationId, invocation.Request.ParentAttemptId);
    }

    internal Task<TResult> Run<TScope, TActor, TMessage, TResult>(
        string implementation,
        Func<TargetedRecord, TMessage> decode,
        Func<CancellationToken, ValueTask<TScope>> acquireScope,
        Func<TScope, TActor> createActor,
        Func<TActor, TMessage, CancellationToken, Task<TResult>> handle,
        CancellationToken cancellationToken = default)
        where TScope : class, IAsyncDisposable
        where TActor : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(implementation);
        ArgumentNullException.ThrowIfNull(decode);
        ArgumentNullException.ThrowIfNull(acquireScope);
        ArgumentNullException.ThrowIfNull(createActor);
        ArgumentNullException.ThrowIfNull(handle);
        var message = DecodeOnce(implementation, decode);
        return ScopedAttemptExecutor.Run(message, acquireScope, createActor, handle, cancellationToken);
    }

    internal Task<AttemptObservation<TResult>> Observe<TScope, TActor, TMessage, TResult>(
        string implementation,
        Func<TargetedRecord, TMessage> decode,
        Func<CancellationToken, ValueTask<TScope>> acquireScope,
        Func<TScope, TActor> createActor,
        Func<TActor, TMessage, CancellationToken, Task<TResult>> handle,
        CancellationToken cancellationToken = default)
        where TScope : class, IAsyncDisposable
        where TActor : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(implementation);
        ArgumentNullException.ThrowIfNull(decode);
        ArgumentNullException.ThrowIfNull(acquireScope);
        ArgumentNullException.ThrowIfNull(createActor);
        ArgumentNullException.ThrowIfNull(handle);
        return ObserveDecoded(implementation, decode,
            message => ScopedAttemptExecutor.Observe(message, acquireScope, createActor, handle, cancellationToken));
    }

    internal Task<AttemptObservation<TResult>> ObserveOwned<TActor, TMessage, TResult>(
        string implementation,
        Func<TargetedRecord, TMessage> decode,
        Func<AttemptResourceScope, CancellationToken, ValueTask> configure,
        Func<AttemptResourceScope, TActor> createActor,
        Func<TActor, TMessage, CancellationToken, Task<TResult>> handle,
        CancellationToken cancellationToken = default)
        where TActor : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(implementation);
        ArgumentNullException.ThrowIfNull(decode);
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(createActor);
        ArgumentNullException.ThrowIfNull(handle);
        return ObserveDecoded(implementation, decode,
            message => ScopedAttemptExecutor.ObserveOwned(message, configure, createActor, handle, cancellationToken));
    }

    internal Task<AttemptObservation<TResult>> ObserveOwnedWithContext<TActor, TMessage, TResult>(
        string implementation,
        Func<TargetedRecord, TMessage> decode,
        Func<AttemptInvocationContext, AttemptResourceScope, CancellationToken, ValueTask> configure,
        Func<AttemptInvocationContext, AttemptResourceScope, TActor> createActor,
        Func<TActor, TMessage, CancellationToken, Task<TResult>> handle,
        CancellationToken cancellationToken = default)
        where TActor : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(implementation);
        ArgumentNullException.ThrowIfNull(decode);
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(createActor);
        ArgumentNullException.ThrowIfNull(handle);
        return ObserveDecoded(implementation, decode,
            message => ScopedAttemptExecutor.ObserveOwned(message,
                (scope, token) => configure(context, scope, token),
                scope => createActor(context, scope), handle, cancellationToken));
    }

    private TMessage DecodeOnce<TMessage>(string implementation, Func<TargetedRecord, TMessage> decode)
    {
        BeginOnce(implementation);
        return decode(invocation);
    }

    private Task<AttemptObservation<TResult>> ObserveDecoded<TMessage, TResult>(
        string implementation, Func<TargetedRecord, TMessage> decode,
        Func<TMessage, Task<AttemptObservation<TResult>>> execute)
    {
        BeginOnce(implementation);
        TMessage message;
        try { message = decode(invocation); }
        catch (Exception error)
        {
            return Task.FromResult(new AttemptObservation<TResult>(false, default, error, null, null));
        }
        return execute(message);
    }

    private void BeginOnce(string implementation)
    {
        if (!string.Equals(implementation, invocation.SelectedImplementation, StringComparison.Ordinal))
            throw new InvalidOperationException("The implementation does not match the recorded selection.");
        if (Interlocked.CompareExchange(ref started, 1, 0) != 0)
            throw new InvalidOperationException("This claimed-attempt wrapper has already started.");
    }
}
