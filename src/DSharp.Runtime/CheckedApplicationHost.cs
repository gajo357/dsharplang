using System.Collections.Frozen;

namespace DSharp.Runtime;

internal sealed record CheckedHostSpecialization(string Actor, Type ActorType, IReadOnlyList<Type> ResourceTypes)
{
    internal Delegate? CanHandle { get; init; }
    internal bool RequiresDispatcher { get; init; }
    internal Delegate? CreateActor { get; init; }
    internal Delegate? InvokeHandle { get; init; }
}

internal enum CheckedSelectionStatus { Unavailable, Selected, PredicateFault }

internal sealed record CheckedSelection(CheckedSelectionStatus Status, string RequestedTarget,
    string? SelectedActor = null, Type? ActorType = null, Type? MessageType = null, Type? ResultType = null);

internal sealed record CheckedHostDeclaration<TResource, TMessage, TResult>(
    string Target,
    string ResourceInterface,
    object Provider,
    bool RequiresDispatcher,
    Func<TResource, object?, object>? CreateActor,
    Func<object, TMessage, Task<TResult>>? InvokeHandle)
    where TResource : class
{
    internal Type? DefaultActorType { get; init; }
    internal IReadOnlyList<CheckedHostSpecialization> Specializations { get; init; } = Array.Empty<CheckedHostSpecialization>();
    internal Func<TResource, AttemptResourceScope, CancellationToken, ValueTask<TResource>>? AcquireAttemptResource { get; init; }
}

internal delegate Task<AttemptObservation<TResult>> CheckedAttempt<TMessage, TResult>(TMessage message, CancellationToken cancellationToken);

internal sealed record CheckedTargetedExecution<TMessage, TResult>(TargetedIntakeRoute<TMessage, TResult> Route,
    FrozenDictionary<string, CheckedAttempt<TMessage, TResult>> Implementations);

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
    private sealed record ReadyRoute(CheckedHostDeclaration<TResource, TMessage, TResult> Declaration,
        TResource Resource, IActorDispatcher? Dispatcher)
    {
        internal bool IsDefaultOnly => Declaration.Specializations.Count == 0;
        internal CheckedTargetedExecution<TMessage, TResult>? TargetedExecution { get; init; }

        internal Task<AttemptObservation<TResult>> ObserveDefault(TMessage message, CancellationToken cancellationToken)
            => Observe(message, cancellationToken, Declaration.CreateActor!, Declaration.InvokeHandle!, usesResource: true);

        internal ReadyRoute WithTargetedExecution(CheckedTargetedDispatcher<TMessage, TResult> dispatcher)
        {
            var target = dispatcher.CurrentRoute;
            var implementations = new Dictionary<string, CheckedAttempt<TMessage, TResult>>(StringComparer.Ordinal);
            if (Declaration.CreateActor is not null && Declaration.InvokeHandle is not null)
                implementations.Add(target.ImplementationId, ObserveDefault);
            foreach (var candidate in Declaration.Specializations)
            {
                if (candidate.CreateActor is not Func<TResource, object?, object> create ||
                    candidate.InvokeHandle is not Func<object, TMessage, Task<TResult>> invoke) continue;
                var usesResource = candidate.ResourceTypes.Count != 0;
                implementations.Add(dispatcher.SpecializationId(candidate.ActorType),
                    (message, token) => Observe(message, token, create, invoke, usesResource));
            }
            return this with { TargetedExecution = new(target, implementations.ToFrozenDictionary(StringComparer.Ordinal)) };
        }

        private Task<AttemptObservation<TResult>> Observe(TMessage message, CancellationToken cancellationToken,
            Func<TResource, object?, object> create, Func<object, TMessage, Task<TResult>> invoke, bool usesResource)
        {
            var attemptResource = Resource;
            return ScopedAttemptExecutor.ObserveOwned(message, async (scope, token) =>
            {
                token.ThrowIfCancellationRequested();
                if (usesResource && Declaration.AcquireAttemptResource is { } acquire)
                    attemptResource = await acquire(Resource, scope, token).ConfigureAwait(false)
                        ?? throw new InvalidOperationException("The attempt resource binding returned no resource.");
            }, _ => create(attemptResource, Dispatcher), (instance, input, _) => invoke(instance, input), cancellationToken);
        }
    }

    private readonly object gate = new();
    private readonly CancellationTokenSource shutdownCancellation = new();
    private readonly TaskCompletionSource startupFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool startupCalled;
    private FrozenDictionary<string, ReadyRoute>? registry;
    private OpenedHostProvider<TResource>? providerOwner;
    private TaskCompletionSource<HostShutdownResult>? shutdown;
    private TaskCompletionSource? attemptsDrained;
    private int activeAttempts;

    internal bool IsReady
    {
        get { lock (gate) return registry is not null; }
    }

    internal IReadOnlyList<CheckedHostSpecialization>? GetSpecializations(string target)
    {
        lock (gate) return registry is not null && registry.TryGetValue(target, out var route) ? route.Declaration.Specializations : null;
    }

    internal CheckedSelection Select(string target, TMessage message)
    {
        ReadyRoute route;
        lock (gate)
        {
            if (registry is null || !registry.TryGetValue(target, out route!))
                return new(CheckedSelectionStatus.Unavailable, target);
            activeAttempts++;
        }
        try { return EvaluateSelection(route.Declaration, message); }
        finally { LeaveAdmission(); }
    }

    private static CheckedSelection EvaluateSelection(CheckedHostDeclaration<TResource, TMessage, TResult> declaration,
        TMessage message)
    {
        var target = declaration.Target;
        // Metadata-only declarations can start for inspection, but cannot select.
        if (declaration.DefaultActorType is not { } fallback || declaration.Specializations is [{ CanHandle: null }, ..])
            return new(CheckedSelectionStatus.Unavailable, target);
        try
        {
            foreach (var candidate in declaration.Specializations)
                if (((Func<TMessage, bool>)candidate.CanHandle!)(message))
                    return new(CheckedSelectionStatus.Selected, target, candidate.Actor, candidate.ActorType, typeof(TMessage), typeof(TResult));
            return new(CheckedSelectionStatus.Selected, target, target, fallback, typeof(TMessage), typeof(TResult));
        }
        catch (Exception)
        {
            return new(CheckedSelectionStatus.PredicateFault, target);
        }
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
                !typeof(TResource).IsInterface || SnapshotSpecializations(declaration, dispatcher is not null) is not { } specializations)
                return new(HostStartupFailureKind.Registration);
            var defaultOnly = specializations.Count == 0;
            if ((declaration.CreateActor is null) != (declaration.InvokeHandle is null) ||
                defaultOnly && declaration.CreateActor is null ||
                declaration.CreateActor is not null && declaration.RequiresDispatcher && dispatcher is null)
                return new(HostStartupFailureKind.Registration);

            // Settings precede the provider. The actor depends on that exact
            // provider, as does each candidate with an interface dependency.
            var binding = ReferenceEquals(declaration.Provider, provider) ? 1 : -1;
            int[][] dependencies = [[], [0], [binding], .. specializations.Select(candidate =>
                candidate.ResourceTypes.Count == 0 ? Array.Empty<int>() : new[] { binding })];
            if (!HostDependencyGraph.TryCreate(dependencies, out _, out _))
                return new(HostStartupFailureKind.Registration);
            var frozenDeclaration = declaration with { Specializations = specializations };
            if (dispatcher is ICheckedTargetedDispatcher targeted &&
                !targeted.Bind(this, declaration.Target, typeof(TResult), specializations,
                    (TMessage message) => EvaluateSelection(frozenDeclaration, message)))
                return new(HostStartupFailureKind.Registration);

            phase = HostStartupFailureKind.Configuration;
            var (snapshot, error) = settings.ResolveCaptured(profile, capturedSettings, token);
            if (snapshot is null) return new(HostStartupFailureKind.Configuration, error);
            token.ThrowIfCancellationRequested();

            phase = HostStartupFailureKind.Provider;
            acquired = await open(provider, snapshot, token).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The provider returned no acquisition.");
            // The single typed resource slot serves the fallback and all
            // candidates whose validated dependency points to that slot.
            var ready = new ReadyRoute(frozenDeclaration, acquired.Instance, dispatcher);
            if (dispatcher is CheckedTargetedDispatcher<TMessage, TResult> targetedDispatcher)
                ready = ready.WithTargetedExecution(targetedDispatcher);
            var frozen = new Dictionary<string, ReadyRoute>(StringComparer.Ordinal)
            {
                [declaration.Target] = ready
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

    private static IReadOnlyList<CheckedHostSpecialization>? SnapshotSpecializations(
        CheckedHostDeclaration<TResource, TMessage, TResult> declaration, bool hasDispatcher)
    {
        var candidates = declaration.Specializations.ToArray();
        if (candidates.Length == 0) return Array.Empty<CheckedHostSpecialization>();
        if (declaration.DefaultActorType is not { IsClass: true, ContainsGenericParameters: false } fallback)
            return null;

        var names = new HashSet<string>(StringComparer.Ordinal) { declaration.Target };
        var actorTypes = new HashSet<Type> { fallback };
        var predicateCount = 0;
        for (var index = 0; index < candidates.Length; index++)
        {
            var candidate = candidates[index];
            if (candidate is null || string.IsNullOrWhiteSpace(candidate.Actor) || !names.Add(candidate.Actor) ||
                candidate.ActorType is not { IsClass: true, ContainsGenericParameters: false } || !actorTypes.Add(candidate.ActorType))
                return null;
            var resources = candidate.ResourceTypes.ToArray();
            if (resources.Any(type => type != typeof(TResource))) return null;
            if (candidate.CanHandle is { } predicate)
            {
                if (predicate.GetType() != typeof(Func<TMessage, bool>) || predicate.GetInvocationList().Length != 1) return null;
                predicateCount++;
            }
            if (candidate.CreateActor is not null || candidate.InvokeHandle is not null)
            {
                if (candidate.CreateActor is not Func<TResource, object?, object> create ||
                    candidate.InvokeHandle is not Func<object, TMessage, Task<TResult>> invoke ||
                    create.GetInvocationList().Length != 1 || invoke.GetInvocationList().Length != 1 ||
                    candidate.RequiresDispatcher && !hasDispatcher) return null;
            }
            candidates[index] = candidate with { ResourceTypes = Array.AsReadOnly(resources) };
        }
        return predicateCount == 0 || predicateCount == candidates.Length ? Array.AsReadOnly(candidates) : null;
    }

    private bool IsStopping()
    {
        lock (gate) return shutdown is not null;
    }

    internal async Task<AttemptObservation<TResult>?> TryRunAsync(string target, TMessage message,
        CancellationToken cancellationToken = default)
    {
        ReadyRoute route;
        lock (gate)
        {
            if (registry is null || !registry.TryGetValue(target, out route!) || !route.IsDefaultOnly) return null;
            activeAttempts++;
        }
        try
        {
            return await route.ObserveDefault(message, cancellationToken).ConfigureAwait(false);
        }
        finally { LeaveAdmission(); }
    }

    internal async Task<T> TryRunTargetedAsync<T>(ITargetedIntakeStore store,
        Func<CheckedTargetedExecution<TMessage, TResult>, Task<T>> execute, T unavailable)
    {
        CheckedTargetedExecution<TMessage, TResult> execution;
        lock (gate)
        {
            var registered = registry?.Values.Single();
            if (registered is not { TargetedExecution: { } targeted, Dispatcher: CheckedTargetedDispatcher<TMessage, TResult> dispatcher } ||
                dispatcher.RouteFor(store) is null) return unavailable;
            execution = targeted;
            activeAttempts++;
        }
        try { return await execute(execution).ConfigureAwait(false); }
        finally { LeaveAdmission(); }
    }

    bool ICheckedHostAdmission.TryRun(Action submit)
    {
        lock (gate)
        {
            if (registry?.Values.Single().Dispatcher is not ICheckedTargetedDispatcher) return false;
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
