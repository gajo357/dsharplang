using System.Collections.Frozen;

namespace DSharp.Runtime;

internal sealed record CheckedHostDeclaration<TResource, TMessage, TResult>(
    string Target,
    string ResourceInterface,
    object Provider,
    bool RequiresDispatcher,
    Func<TResource, object?, object> CreateActor,
    Func<object, TMessage, Task<TResult>> InvokeHandle)
    where TResource : class
{
    internal Func<TResource, AttemptResourceScope, CancellationToken, ValueTask<TResource>>? AcquireAttemptResource { get; init; }
}

internal sealed record CheckedTargetedExecution<TMessage, TResult>(TargetedIntakeRoute<TMessage, TResult> Route,
    Func<TMessage, CancellationToken, Task<AttemptObservation<TResult>>> Observe);

internal sealed class OpenedHostProvider<TResource> where TResource : class
{
    internal OpenedHostProvider(TResource instance, Func<ValueTask> release)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(release);
        Instance = instance;
        Release = release;
    }

    internal TResource Instance { get; }
    internal Func<ValueTask> Release { get; }
}

internal enum HostStartupFailureKind { Registration, Configuration, Provider, Cancelled }

internal sealed record HostStartupFailure(HostStartupFailureKind Kind, ConfigurationResolutionError? ConfigurationError = null,
    bool CleanupFailed = false);

internal sealed record HostShutdownResult(bool CancellationCallbackFailed, bool CleanupFailed);

internal sealed class CheckedApplicationHost<TResource, TMessage, TResult> : ICheckedHostAdmission where TResource : class
{
    private sealed record ReadyActor(CheckedHostDeclaration<TResource, TMessage, TResult> Declaration,
        TResource Resource, IActorDispatcher? Dispatcher)
    {
        internal Task<AttemptObservation<TResult>> Observe(TMessage message, CancellationToken cancellationToken)
        {
            var attemptResource = Resource;
            return ScopedAttemptExecutor.ObserveOwned(message, async (scope, token) =>
            {
                token.ThrowIfCancellationRequested();
                if (Declaration.AcquireAttemptResource is { } acquire)
                    attemptResource = await acquire(Resource, scope, token).ConfigureAwait(false)
                        ?? throw new InvalidOperationException("The attempt resource binding returned no resource.");
            }, _ => Declaration.CreateActor(attemptResource, Dispatcher),
                (instance, input, _) => Declaration.InvokeHandle(instance, input), cancellationToken);
        }
    }

    private readonly object gate = new();
    private readonly CancellationTokenSource shutdownCancellation = new();
    private readonly TaskCompletionSource startupFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool startupCalled;
    private FrozenDictionary<string, ReadyActor>? registry;
    private OpenedHostProvider<TResource>? providerOwner;
    private TaskCompletionSource<HostShutdownResult>? shutdown;
    private TaskCompletionSource? attemptsDrained;
    private int activeAttempts;

    internal bool IsReady
    {
        get { lock (gate) return registry is not null; }
    }

    internal async Task<HostStartupFailure?> StartAsync<TProvider>(TProvider provider,
        Func<TProvider, CheckedHostDeclaration<TResource, TMessage, TResult>> configure,
        ConfigurationRegistration settings, string? profile, IEnumerable<KeyValuePair<string, string>> capturedSettings,
        Func<TProvider, JsonScalarRecord, CancellationToken, ValueTask<OpenedHostProvider<TResource>>> open,
        CancellationToken cancellationToken = default, IActorDispatcher? dispatcher = null) where TProvider : class
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(capturedSettings);
        ArgumentNullException.ThrowIfNull(open);
        lock (gate)
        {
            if (startupCalled || shutdown is not null)
                throw new InvalidOperationException("A startup attempt has already been made or the host is stopping.");
            startupCalled = true;
        }

        var startupCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, shutdownCancellation.Token);
        var token = startupCancellation.Token;
        OpenedHostProvider<TResource>? acquired = null;
        var phase = HostStartupFailureKind.Registration;
        try
        {
            token.ThrowIfCancellationRequested();
            var declaration = configure(provider);
            if (declaration is null || string.IsNullOrEmpty(declaration.Target) || string.IsNullOrEmpty(declaration.ResourceInterface) ||
                !typeof(TResource).IsInterface || declaration.CreateActor is null || declaration.InvokeHandle is null ||
                declaration.RequiresDispatcher && dispatcher is null)
                return new(HostStartupFailureKind.Registration);

            // Settings precede the provider. The actor depends on that exact
            // provider, supplied to the generated entry by this host.
            var binding = ReferenceEquals(declaration.Provider, provider) ? 1 : -1;
            if (!HostDependencyGraph.TryCreate([[], [0], [binding]], out _, out _))
                return new(HostStartupFailureKind.Registration);
            if (dispatcher is ICheckedTargetedDispatcher targeted &&
                !targeted.Bind(this, declaration.Target, typeof(TMessage), typeof(TResult)))
                return new(HostStartupFailureKind.Registration);

            phase = HostStartupFailureKind.Configuration;
            var (snapshot, error) = settings.ResolveCaptured(profile, capturedSettings, token);
            if (snapshot is null) return new(HostStartupFailureKind.Configuration, error);
            token.ThrowIfCancellationRequested();

            phase = HostStartupFailureKind.Provider;
            acquired = await open(provider, snapshot, token).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The provider returned no acquisition.");
            var frozen = new Dictionary<string, ReadyActor>(StringComparer.Ordinal)
            {
                [declaration.Target] = new(declaration, acquired.Instance, dispatcher)
            }.ToFrozenDictionary(StringComparer.Ordinal);

            lock (gate)
            {
                token.ThrowIfCancellationRequested();
                if (shutdown is not null) throw new OperationCanceledException();
                providerOwner = acquired;
                registry = frozen;
            }
            return null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested || IsStopping())
        {
            return new(HostStartupFailureKind.Cancelled, CleanupFailed: await ReleaseFailedAsync(acquired).ConfigureAwait(false));
        }
        catch (Exception)
        {
            return new(phase, CleanupFailed: await ReleaseFailedAsync(acquired).ConfigureAwait(false));
        }
        finally
        {
            startupCancellation.Dispose();
            startupFinished.TrySetResult();
        }
    }

    private bool IsStopping()
    {
        lock (gate) return shutdown is not null;
    }

    internal async Task<AttemptObservation<TResult>?> TryRunAsync(string target, TMessage message,
        CancellationToken cancellationToken = default)
    {
        ReadyActor actor;
        lock (gate)
        {
            if (registry is null || !registry.TryGetValue(target, out actor!)) return null;
            activeAttempts++;
        }
        try
        {
            return await actor.Observe(message, cancellationToken).ConfigureAwait(false);
        }
        finally { LeaveAdmission(); }
    }

    internal async Task<T> TryRunTargetedAsync<T>(ITargetedIntakeStore store,
        Func<CheckedTargetedExecution<TMessage, TResult>, Task<T>> execute, T unavailable)
    {
        CheckedTargetedExecution<TMessage, TResult> execution;
        lock (gate)
        {
            // The checked startup path freezes exactly one default recipe.
            var actor = registry?.Values.Single();
            if (actor?.Dispatcher is not CheckedTargetedDispatcher<TMessage, TResult> dispatcher ||
                dispatcher.RouteFor(store) is not { } route) return unavailable;
            execution = new(route, actor.Observe);
            activeAttempts++;
        }
        try { return await execute(execution).ConfigureAwait(false); }
        finally { LeaveAdmission(); }
    }

    bool ICheckedHostAdmission.TryRun(Action submit)
    {
        lock (gate)
        {
            if (registry is null) return false;
            activeAttempts++;
        }
        try { submit(); return true; }
        finally { LeaveAdmission(); }
    }

    private void LeaveAdmission()
    {
        lock (gate)
        {
            activeAttempts--;
            if (activeAttempts == 0) attemptsDrained?.TrySetResult();
        }
    }

    internal Task<HostShutdownResult> StopAsync()
    {
        TaskCompletionSource<HostShutdownResult> completion;
        Task starting;
        Task draining;
        lock (gate)
        {
            if (shutdown is not null) return shutdown.Task;
            shutdown = completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            registry = null;
            starting = startupCalled ? startupFinished.Task : Task.CompletedTask;
            draining = activeAttempts == 0 ? Task.CompletedTask :
                (attemptsDrained = new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
        }
        _ = FinishShutdownAsync(starting, draining, completion);
        return completion.Task;
    }

    private async Task FinishShutdownAsync(Task starting, Task draining, TaskCompletionSource<HostShutdownResult> completion)
    {
        var cancellationCallbackFailed = false;
        if (!starting.IsCompleted)
        {
            try { await shutdownCancellation.CancelAsync().ConfigureAwait(false); }
            catch (AggregateException) { cancellationCallbackFailed = true; }
        }
        await starting.ConfigureAwait(false);
        await draining.ConfigureAwait(false);

        OpenedHostProvider<TResource>? owned;
        lock (gate)
        {
            owned = providerOwner;
            providerOwner = null;
        }
        var cleanupFailed = await ReleaseFailedAsync(owned).ConfigureAwait(false);
        shutdownCancellation.Dispose();
        completion.SetResult(new(cancellationCallbackFailed, cleanupFailed));
    }

    private static async ValueTask<bool> ReleaseFailedAsync(OpenedHostProvider<TResource>? provider)
    {
        if (provider is null) return false;
        try { await provider.Release().ConfigureAwait(false); return false; }
        catch (Exception) { return true; }
    }
}
