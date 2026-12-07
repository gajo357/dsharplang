using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace DSharp.Runtime;

// Reserve only resources explicitly transferred into an attempt's ownership.
// Weak keys do not keep an object alive; a resource cannot be reacquired while
// its owner's release callback is still running. Provider-specific safety after
// a failed release remains the caller's responsibility.
internal static class AttemptOwnedResources
{
    private static readonly ConditionalWeakTable<object, object> Owned = new();
    private static readonly object Marker = new();

    internal static bool TryReserve(object resource) => Owned.TryAdd(resource, Marker);
    internal static void Released(object resource) => Owned.Remove(resource);
}

// Internal per-attempt ownership only. The caller supplies the resource
// bindings; this scope does not select providers or establish lease ownership.
internal sealed class AttemptResourceScope : IAsyncDisposable
{
    private enum ScopeState { Configuring, Ready, Disposed }
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly HashSet<object> owned = new(ReferenceEqualityComparer.Instance);
    private readonly List<Func<ValueTask>> releases = [];
    private ScopeState state;
    private Task? cleanup;

    private AttemptResourceScope() { }

    internal sealed record Creation(AttemptResourceScope? Scope, Exception? SetupException, Exception? CleanupException);

    // Preserve both phases for an observing executor. The original throwing
    // factory remains available with its existing exception behavior.
    internal static async ValueTask<Creation> CreateObservedAsync(
        Func<AttemptResourceScope, CancellationToken, ValueTask> configure,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var scope = new AttemptResourceScope();
        try
        {
            await configure(scope, cancellationToken).ConfigureAwait(false);
            await scope.gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (scope.state != ScopeState.Configuring)
                    throw new InvalidOperationException("The resource scope is no longer configuring.");
                scope.state = ScopeState.Ready;
            }
            finally { scope.gate.Release(); }
            return new Creation(scope, null, null);
        }
        catch (Exception setup)
        {
            Exception? cleanup = null;
            try { await scope.DisposeAsync().ConfigureAwait(false); }
            catch (Exception error) { cleanup = error; }
            return new Creation(null, setup, cleanup);
        }
    }

    internal static async ValueTask<AttemptResourceScope> CreateAsync(
        Func<AttemptResourceScope, CancellationToken, ValueTask> configure,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var scope = new AttemptResourceScope();
        try
        {
            await configure(scope, cancellationToken).ConfigureAwait(false);
            await scope.gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (scope.state != ScopeState.Configuring)
                    throw new InvalidOperationException("The resource scope is no longer configuring.");
                scope.state = ScopeState.Ready;
            }
            finally { scope.gate.Release(); }
            return scope;
        }
        catch
        {
            await scope.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    internal async ValueTask<T> AcquireAsync<T>(
        Func<CancellationToken, ValueTask<T>> acquire,
        Func<T, ValueTask> release,
        CancellationToken cancellationToken = default) where T : class
    {
        ArgumentNullException.ThrowIfNull(acquire);
        ArgumentNullException.ThrowIfNull(release);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (state != ScopeState.Configuring)
                throw new InvalidOperationException("Resources can only be acquired while configuring the scope.");
            var resource = await acquire(cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Resource acquisition returned null.");
            if (owned.Contains(resource))
                throw new InvalidOperationException("A resource cannot be owned twice by the same scope.");
            if (!AttemptOwnedResources.TryReserve(resource))
                throw new InvalidOperationException("The resource is already owned by another attempt.");
            owned.Add(resource);
            releases.Add(async () =>
            {
                try { await release(resource).ConfigureAwait(false); }
                finally { AttemptOwnedResources.Released(resource); }
            });
            return resource;
        }
        finally { gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        TaskCompletionSource? owner = null;
        Task pending;
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (cleanup is null)
            {
                state = ScopeState.Disposed;
                owner = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                cleanup = owner.Task;
            }
            pending = cleanup;
        }
        finally { gate.Release(); }

        if (owner is not null)
        {
            try { await ReleaseAllAsync().ConfigureAwait(false); owner.TrySetResult(); }
            catch (Exception error) { owner.TrySetException(error); }
        }
        await pending.ConfigureAwait(false);
    }

    private async Task ReleaseAllAsync()
    {
        var errors = new List<Exception>();
        for (var i = releases.Count - 1; i >= 0; i--)
        {
            try { await releases[i]().ConfigureAwait(false); }
            catch (Exception error) { errors.Add(error); }
        }
        if (errors.Count == 1) ExceptionDispatchInfo.Capture(errors[0]).Throw();
        if (errors.Count > 1) throw new AggregateException("Multiple resource releases failed.", errors);
    }
}
