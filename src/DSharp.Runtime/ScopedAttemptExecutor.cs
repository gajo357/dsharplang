using System.Runtime.CompilerServices;

namespace DSharp.Runtime;

// Weak keys cover this loaded runtime's scoped executor paths without keeping
// actors alive or claiming to track executions outside those paths.
internal static class AttemptActorInstances
{
    private static readonly ConditionalWeakTable<object, object> StartedActors = new();
    private static readonly object Marker = new();

    internal static void Reserve(object actor)
    {
        if (!StartedActors.TryAdd(actor, Marker))
            throw new InvalidOperationException("The actor instance has already been used by a scoped attempt.");
    }
}

// A scope is owned by one attempt. A duplicate acquisition does not transfer
// ownership, so its caller must not dispose the first attempt's scope.
internal static class AttemptScopeInstances
{
    private static readonly ConditionalWeakTable<object, object> StartedScopes = new();
    private static readonly object Marker = new();

    internal static void Reserve(object scope)
    {
        if (!StartedScopes.TryAdd(scope, Marker))
            throw new InvalidOperationException("The resource scope has already been used by a scoped attempt.");
    }
}

// Provisional internal execution seam. Selection, durability and factory
// freshness are the caller's responsibility; no public runtime API is implied.
internal static class ScopedAttemptExecutor
{
    internal static async Task<AttemptObservation<TResult>> ObserveOwned<TActor, TMessage, TResult>(
        TMessage message,
        Func<AttemptResourceScope, CancellationToken, ValueTask> configure,
        Func<AttemptResourceScope, TActor> createActor,
        Func<TActor, TMessage, CancellationToken, Task<TResult>> handle,
        CancellationToken cancellationToken = default)
        where TActor : class
    {
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(createActor);
        ArgumentNullException.ThrowIfNull(handle);
        var creation = await AttemptResourceScope.CreateObservedAsync(configure, cancellationToken).ConfigureAwait(false);
        if (creation.Scope is null)
            return new AttemptObservation<TResult>(false, default, creation.SetupException, null, creation.CleanupException);
        return await Observe(message, _ => ValueTask.FromResult(creation.Scope), createActor, handle, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<AttemptObservation<TResult>> Observe<TScope, TActor, TMessage, TResult>(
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

        TScope scope;
        try
        {
            scope = await acquireScope(cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Scope acquisition returned null.");
            AttemptScopeInstances.Reserve(scope);
        }
        catch (Exception error)
        {
            return new AttemptObservation<TResult>(false, default, error, null, null);
        }

        var hasResult = false;
        TResult? result = default;
        Exception? setupException = null, handleException = null, cleanupException = null;
        try
        {
            var actor = createActor(scope)
                ?? throw new InvalidOperationException("Actor factory returned null.");
            AttemptActorInstances.Reserve(actor);
            try
            {
                var pending = handle(actor, message, cancellationToken)
                    ?? throw new InvalidOperationException("Actor Handle returned a null task.");
                result = await pending.ConfigureAwait(false);
                hasResult = true;
            }
            catch (Exception error) { handleException = error; }
        }
        catch (Exception error) { setupException = error; }
        finally
        {
            try { await scope.DisposeAsync().ConfigureAwait(false); }
            catch (Exception error) { cleanupException = error; }
        }
        return new AttemptObservation<TResult>(hasResult, result, setupException, handleException, cleanupException);
    }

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
        AttemptScopeInstances.Reserve(scope);
        try
        {
            var actor = createActor(scope)
                ?? throw new InvalidOperationException("Actor factory returned null.");
            AttemptActorInstances.Reserve(actor);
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
