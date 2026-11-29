namespace DSharp.Runtime;

// Provisional internal execution seam. Selection, durability and factory
// freshness are the caller's responsibility; no public runtime API is implied.
internal static class ScopedAttemptExecutor
{
    internal static async Task<TResult> Run<TScope, TActor, TMessage, TResult>(
        TMessage message,
        Func<CancellationToken, ValueTask<TScope>> acquireScope,
        Func<TScope, TActor> createActor,
        Func<TActor, TMessage, CancellationToken, Task<TResult>> handle,
        CancellationToken cancellationToken = default)
        where TScope : class, IAsyncDisposable
        where TActor : class
    {
        ArgumentNullException.ThrowIfNull(acquireScope);
        ArgumentNullException.ThrowIfNull(createActor);
        ArgumentNullException.ThrowIfNull(handle);

        var scope = await acquireScope(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Scope acquisition returned null.");
        try
        {
            var actor = createActor(scope)
                ?? throw new InvalidOperationException("Actor factory returned null.");
            var result = handle(actor, message, cancellationToken)
                ?? throw new InvalidOperationException("Actor Handle returned a null task.");
            return await result.ConfigureAwait(false);
        }
        finally
        {
            await scope.DisposeAsync().ConfigureAwait(false);
        }
    }
}
