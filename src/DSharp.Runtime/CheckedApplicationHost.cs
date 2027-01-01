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

internal sealed record CheckedHostSubscription(string Id, string Target, Type MessageType);

internal sealed record FrozenHostSubscription(CheckedHostSubscription Declaration, string ContractId,
    JsonContractIdentity Contract);

internal sealed record SelectedHostSubscription(FrozenHostSubscription Subscription, CheckedSelection Route);

internal sealed record CheckedSubscriptionSelection(CheckedSelectionStatus Status,
    IReadOnlyList<SelectedHostSubscription> Selections, string? FailedSubscriptionId = null);

internal abstract record CheckedHostRegistration<TResource>(string Target, string ResourceInterface, object Provider)
    where TResource : class
{
    internal abstract IReadOnlyList<CheckedHostSpecialization> Specializations { get; init; }
    internal abstract IReadOnlyList<CheckedHostSubscription> Subscriptions { get; init; }
    internal abstract (string Id, JsonContractIdentity Identity)? SubscriptionContract { get; }
    internal abstract CheckedHostRegistration<TResource>? Freeze(bool hasDispatcher);
    internal abstract CheckedSelection SelectSubscription(object? message);
    internal abstract Delegate? BindTargeted(CheckedTargetedRoute route);
    internal abstract CheckedTargetedExecution CreateTargetedExecution(TResource resource, CheckedTargetedDispatcher dispatcher);
    internal abstract FrozenHostSchedule? PrepareSchedule(string applicationId, CheckedHostSchedule schedule,
        CheckedTargetedRoute route);
}

internal sealed record CheckedHostDeclaration<TResource, TMessage, TResult>(
    string Target,
    string ResourceInterface,
    object Provider,
    bool RequiresDispatcher,
    Func<TResource, object?, object>? CreateActor,
    Func<object, TMessage, Task<TResult>>? InvokeHandle)
    : CheckedHostRegistration<TResource>(Target, ResourceInterface, Provider) where TResource : class
{
    internal Type? DefaultActorType { get; init; }
    internal override IReadOnlyList<CheckedHostSpecialization> Specializations { get; init; } = Array.Empty<CheckedHostSpecialization>();
    internal override IReadOnlyList<CheckedHostSubscription> Subscriptions { get; init; } = Array.Empty<CheckedHostSubscription>();
    internal IReadOnlyList<CheckedHostCronDescriptor> CronDescriptors { get; init; } = Array.Empty<CheckedHostCronDescriptor>();
    internal TargetedJsonContract<TMessage>? SubscriptionInput { get; init; }
    internal override (string Id, JsonContractIdentity Identity)? SubscriptionContract =>
        SubscriptionInput is { AcceptsInput: true, CanDecode: true } codec ? (codec.Id, codec.Metadata) : null;
    internal Func<TResource, AttemptResourceScope, CancellationToken, ValueTask<TResource>>? AcquireAttemptResource { get; init; }

    internal override CheckedHostRegistration<TResource>? Freeze(bool hasDispatcher)
    {
        var candidates = SnapshotSpecializations(hasDispatcher);
        if (candidates is null || (CreateActor is null) != (InvokeHandle is null) ||
            candidates.Count == 0 && CreateActor is null || CreateActor is not null && RequiresDispatcher && !hasDispatcher)
            return null;
        var subscriptions = Subscriptions.ToArray();
        foreach (var subscription in subscriptions)
        {
            if (subscription is null || subscription.Target != Target || subscription.MessageType != typeof(TMessage))
                return null;
            CheckedTargetedIdentity.Validate(subscription.Id);
        }
        var cron = CronDescriptors.ToArray();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var descriptor in cron)
        {
            if (descriptor is null || descriptor.ActorType != DefaultActorType || descriptor.MessageType != typeof(TMessage) ||
                string.IsNullOrEmpty(descriptor.Expression) || !names.Add(descriptor.Name))
                return null;
            CheckedTargetedIdentity.Validate(descriptor.Name);
        }
        return this with
        {
            Specializations = candidates, Subscriptions = Array.AsReadOnly(subscriptions), CronDescriptors = Array.AsReadOnly(cron)
        };
    }

    internal bool IsDefaultOnly => Specializations.Count == 0;

    internal override CheckedSelection SelectSubscription(object? message) => Select((TMessage)message!);

    internal Task<AttemptObservation<TResult>> ObserveDefault(TResource resource, IActorDispatcher? dispatcher,
        TMessage message, CancellationToken cancellationToken) =>
        Observe(resource, dispatcher, message, cancellationToken, CreateActor!, InvokeHandle!, usesResource: true);

    internal override Delegate? BindTargeted(CheckedTargetedRoute route) =>
        (route as CheckedTargetedRoute<TMessage, TResult>)?.Bind(Specializations, Select);

    internal override FrozenHostSchedule? PrepareSchedule(string applicationId, CheckedHostSchedule schedule,
        CheckedTargetedRoute route)
    {
        if (!IsDefaultOnly || CreateActor is null || InvokeHandle is null ||
            DefaultActorType is not { IsClass: true, ContainsGenericParameters: false } actorType ||
            actorType != schedule.ActorType ||
            schedule.Message?.GetType() != typeof(TMessage) ||
            route is not CheckedTargetedRoute<TMessage, TResult> typed || typed.TargetId != schedule.PublicTargetId ||
            !typed.Route.Input.CanDecode)
            return null;

        if (CronDescriptors.SingleOrDefault(descriptor => descriptor.Name == schedule.DescriptorName) is not { } descriptor ||
            !NumericCronSchedule.TryParse(descriptor.Expression, out var cron) ||
            !ScheduleCalendar.TryBind(cron, schedule.ZoneName, schedule.Rules, schedule.ExpectedCalendar, out var calendar))
            return null;

        calendar.EnsureCoverage(schedule.ActivatedAt.UtcTicks, schedule.ActivatedAt.UtcTicks);
        var input = typed.Route.Input.Encode((TMessage)schedule.Message);
        return new(applicationId, schedule.Name, schedule.Revision, descriptor, calendar, schedule.RecoveryPolicy,
            schedule.ActivatedAt, typed.TargetId, typed.Route.ImplementationId,
            new JsonContractPayload(new JsonContractIdentity(typed.Route.ContractMetadata.ToArray()), input));
    }

    internal override CheckedTargetedExecution CreateTargetedExecution(TResource resource, CheckedTargetedDispatcher dispatcher)
    {
        var binding = (CheckedTargetedRoute<TMessage, TResult>)dispatcher.GetRoute(Target);
        var target = binding.Route;
        var implementations = new Dictionary<string, CheckedTargetedAttempt>(StringComparer.Ordinal);
        if (CreateActor is not null && InvokeHandle is not null)
            Add(target.ImplementationId, (message, token) => ObserveDefault(resource, dispatcher, message, token));
        foreach (var candidate in Specializations)
        {
            if (candidate.CreateActor is not Func<TResource, object?, object> create ||
                candidate.InvokeHandle is not Func<object, TMessage, Task<TResult>> invoke) continue;
            var usesResource = candidate.ResourceTypes.Count != 0;
            Add(binding.SpecializationId(candidate.ActorType),
                (message, token) => Observe(resource, dispatcher, message, token, create, invoke, usesResource));
        }
        return new(target.TargetId, target.Input.CanDecode, target.Input.Metadata, target.ContractMetadata,
            implementations.ToFrozenDictionary(StringComparer.Ordinal));

        void Add(string id, Func<TMessage, CancellationToken, Task<AttemptObservation<TResult>>> observe) =>
            implementations.Add(id, (payload, token) => ObserveEncoded(target, payload, observe, token));
    }

    private static async Task<AttemptObservation<TargetedCompletion>> ObserveEncoded(TargetedIntakeRoute<TMessage, TResult> route,
        byte[] payload, Func<TMessage, CancellationToken, Task<AttemptObservation<TResult>>> observe,
        CancellationToken cancellationToken)
    {
        TMessage message;
        try { message = route.Input.Decode(payload); }
        catch (Exception)
        {
            return new(false, null, new InvalidOperationException("The targeted input could not be decoded."), null, null);
        }

        var attempt = await observe(message, cancellationToken).ConfigureAwait(false);
        if (!attempt.HasResult || attempt.CleanupException is not null)
            return new(false, null, attempt.SetupException, attempt.HandleException, attempt.CleanupException);

        try { return new(true, new(route.Result.Encode(attempt.Result), route.Result.Metadata.Bytes), null, null, null); }
        catch (Exception)
        {
            return new(false, null, null, new InvalidOperationException("The targeted result could not be encoded."), null);
        }
    }

    private Task<AttemptObservation<TResult>> Observe(TResource resource, IActorDispatcher? dispatcher, TMessage message,
        CancellationToken cancellationToken, Func<TResource, object?, object> create, Func<object, TMessage, Task<TResult>> invoke,
        bool usesResource)
    {
        var attemptResource = resource;
        return ScopedAttemptExecutor.ObserveOwned(message, async (scope, token) =>
        {
            token.ThrowIfCancellationRequested();
            if (usesResource && AcquireAttemptResource is { } acquire)
                attemptResource = await acquire(resource, scope, token).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("The attempt resource binding returned no resource.");
        }, _ => create(attemptResource, dispatcher), (instance, input, _) => invoke(instance, input), cancellationToken);
    }

    internal CheckedSelection Select(TMessage message)
    {
        // Metadata-only declarations can start for inspection, but cannot select.
        if (DefaultActorType is not { } fallback || Specializations is [{ CanHandle: null }, ..])
            return new(CheckedSelectionStatus.Unavailable, Target);
        try
        {
            foreach (var candidate in Specializations)
                if (((Func<TMessage, bool>)candidate.CanHandle!)(message))
                    return new(CheckedSelectionStatus.Selected, Target, candidate.Actor, candidate.ActorType, typeof(TMessage), typeof(TResult));
            return new(CheckedSelectionStatus.Selected, Target, Target, fallback, typeof(TMessage), typeof(TResult));
        }
        catch (Exception)
        {
            return new(CheckedSelectionStatus.PredicateFault, Target);
        }
    }

    private IReadOnlyList<CheckedHostSpecialization>? SnapshotSpecializations(bool hasDispatcher)
    {
        var candidates = Specializations.ToArray();
        if (candidates.Length == 0) return Array.Empty<CheckedHostSpecialization>();
        if (DefaultActorType is not { IsClass: true, ContainsGenericParameters: false } fallback)
            return null;

        var names = new HashSet<string>(StringComparer.Ordinal) { Target };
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
}

internal delegate Task<AttemptObservation<TargetedCompletion>> CheckedTargetedAttempt(byte[] payload, CancellationToken cancellationToken);

internal sealed record CheckedTargetedExecution(string TargetId, bool CanDecode, JsonContractIdentity InputContract,
    ReadOnlyMemory<byte> ContractMetadata, FrozenDictionary<string, CheckedTargetedAttempt> Implementations);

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

internal class CheckedApplicationHost<TResource> : ICheckedHostAdmission where TResource : class
{
    private sealed record ReadyRegistry(FrozenDictionary<string, CheckedHostRegistration<TResource>> Routes,
        TResource Resource, IActorDispatcher? Dispatcher, FrozenDictionary<string, CheckedTargetedExecution> TargetedExecution,
        FrozenDictionary<string, FrozenHostSubscription> Subscriptions, FrozenDictionary<string, FrozenHostSchedule> Schedules);

    private readonly object gate = new();
    private readonly CancellationTokenSource shutdownCancellation = new();
    private readonly TaskCompletionSource startupFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool startupCalled;
    private ReadyRegistry? registry;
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
        lock (gate) return registry?.Routes.GetValueOrDefault(target)?.Specializations;
    }

    internal FrozenHostSubscription? GetSubscription(string id)
    {
        lock (gate) return registry?.Subscriptions.GetValueOrDefault(id);
    }

    internal FrozenHostSchedule? GetSchedule(string name, ITargetedIntakeStore store)
    {
        lock (gate)
            return registry is { Dispatcher: CheckedTargetedDispatcher dispatcher } ready && dispatcher.UsesStore(store)
                ? ready.Schedules.GetValueOrDefault(name) : null;
    }

    internal CheckedSubscriptionSelection SelectSubscriptions<TMessage>(TMessage message)
    {
        ReadyRegistry ready;
        lock (gate)
        {
            if (registry is not { } current) return new(CheckedSelectionStatus.Unavailable, []);
            ready = current;
            activeAttempts++;
        }

        try { return SelectSubscriptions(ready, message); }
        finally { LeaveAdmission(); }
    }

    private static CheckedSubscriptionSelection SelectSubscriptions<TMessage>(ReadyRegistry ready, TMessage message)
    {
        var selections = new List<SelectedHostSubscription>();
        foreach (var subscription in ready.Subscriptions.Values)
        {
            var declaration = subscription.Declaration;
            if (declaration.MessageType != typeof(TMessage)) continue;
            // Startup validated the exact message type against this route.
            var selection = ready.Routes[declaration.Target].SelectSubscription(message);
            if (selection.Status != CheckedSelectionStatus.Selected)
                return new(selection.Status, [], declaration.Id);
            selections.Add(new(subscription, selection));
        }
        return new(CheckedSelectionStatus.Selected, selections.AsReadOnly());
    }

    internal PublicationAcceptResult AcceptPublication<TMessage>(ICheckedPublicationIntakeStore store,
        string submissionId, TargetedJsonContract<TMessage> input, TMessage message)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(input);
        CheckedTargetedIdentity.Validate(submissionId);

        ReadyRegistry ready;
        CheckedTargetedDispatcher dispatcher;
        lock (gate)
        {
            if (registry is not { Dispatcher: CheckedTargetedDispatcher bound } current || !bound.UsesStore(store))
                throw new CheckedPublicationException(CheckedPublicationProblem.HostUnavailable);
            ready = current;
            dispatcher = bound;
            activeAttempts++;
        }

        try
        {
            if (!input.AcceptsInput || !input.CanDecode)
                throw new CheckedPublicationException(CheckedPublicationProblem.IncompatibleContract);
            byte[] payload;
            try { payload = input.Encode(message); }
            catch (Exception) { throw new CheckedPublicationException(CheckedPublicationProblem.InvalidPayload); }

            var metadata = input.Metadata.Bytes;
            var request = new PublicationRequest(dispatcher.ApplicationId, submissionId, payload, metadata, []);
            // The store resolves matching retained requests before calling this selector.
            return store.AcceptPublication(request, () => SelectPublicationIntents(ready, dispatcher, input.Id, metadata, message));
        }
        finally { LeaveAdmission(); }
    }

    PublicationAcceptResult ICheckedHostAdmission.AcceptPublication<TMessage>(ICheckedPublicationIntakeStore store,
        string submissionId, TargetedJsonContract<TMessage> input, TMessage message) =>
        AcceptPublication(store, submissionId, input, message);

    private static PublicationIntent[] SelectPublicationIntents<TMessage>(ReadyRegistry ready,
        CheckedTargetedDispatcher dispatcher, string contractId, byte[] metadata, TMessage message)
    {
        foreach (var subscription in ready.Subscriptions.Values)
        {
            var declaration = subscription.Declaration;
            if (declaration.MessageType != typeof(TMessage)) continue;
            var route = dispatcher.GetRoute(declaration.Target);
            if (subscription.ContractId != contractId || !subscription.Contract.Matches(metadata) ||
                !route.AcceptsPublicationInput(metadata))
                throw new CheckedPublicationException(CheckedPublicationProblem.IncompatibleContract, declaration.Id);
        }

        var selection = SelectSubscriptions(ready, message);
        if (selection.Status != CheckedSelectionStatus.Selected)
            throw new CheckedPublicationException(selection.Status == CheckedSelectionStatus.PredicateFault
                ? CheckedPublicationProblem.PredicateFault : CheckedPublicationProblem.UnavailableRoute, selection.FailedSubscriptionId);

        var intents = new PublicationIntent[selection.Selections.Count];
        for (var index = 0; index < intents.Length; index++)
        {
            var selected = selection.Selections[index];
            var declaration = selected.Subscription.Declaration;
            var route = dispatcher.GetRoute(declaration.Target);
            var implementation = route.SelectedImplementation(selected.Route)
                ?? throw new CheckedPublicationException(CheckedPublicationProblem.UnavailableRoute, declaration.Id);
            intents[index] = new(declaration.Id, route.TargetId, implementation);
        }
        return intents;
    }

    internal CheckedSelection SelectRoute<TMessage, TResult>(string target, TMessage message)
    {
        CheckedHostDeclaration<TResource, TMessage, TResult> route;
        lock (gate)
        {
            if (registry?.Routes.GetValueOrDefault(target) is not CheckedHostDeclaration<TResource, TMessage, TResult> typed)
                return new(CheckedSelectionStatus.Unavailable, target);
            route = typed;
            activeAttempts++;
        }
        try { return route.Select(message); }
        finally { LeaveAdmission(); }
    }

    internal Task<HostStartupFailure?> StartRoutesAsync<TProvider>(TProvider provider,
        Func<TProvider, IReadOnlyList<CheckedHostRegistration<TResource>>> configure,
        ConfigurationRegistration settings, string? profile, IEnumerable<KeyValuePair<string, string>> capturedSettings,
        Func<TProvider, JsonScalarRecord, CancellationToken, ValueTask<OpenedHostProvider<TResource>>> open,
        CancellationToken cancellationToken = default, IActorDispatcher? dispatcher = null) where TProvider : class =>
        StartRoutesWithSchedulesAsync(provider, configure, settings, profile, capturedSettings, open, null,
            cancellationToken, dispatcher);

    internal async Task<HostStartupFailure?> StartRoutesWithSchedulesAsync<TProvider>(TProvider provider,
        Func<TProvider, IReadOnlyList<CheckedHostRegistration<TResource>>> configure,
        ConfigurationRegistration settings, string? profile, IEnumerable<KeyValuePair<string, string>> capturedSettings,
        Func<TProvider, JsonScalarRecord, CancellationToken, ValueTask<OpenedHostProvider<TResource>>> open,
        CheckedHostScheduleSet? scheduleSet, CancellationToken cancellationToken = default,
        IActorDispatcher? dispatcher = null) where TProvider : class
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
            var declarations = configure(provider);
            if (FreezeRoutes(provider, declarations, dispatcher is not null) is not { } routes ||
                FreezeSubscriptions(routes.Values) is not { } subscriptions ||
                FreezeSchedules(routes, dispatcher, scheduleSet, token) is not { } schedules)
                return new(HostStartupFailureKind.Registration);

            if (dispatcher is CheckedTargetedDispatcher targeted && !targeted.Bind(this, routes))
                return new(HostStartupFailureKind.Registration);

            phase = HostStartupFailureKind.Configuration;
            var (snapshot, error) = settings.ResolveCaptured(profile, capturedSettings, token);
            if (snapshot is null) return new(HostStartupFailureKind.Configuration, error);
            token.ThrowIfCancellationRequested();

            phase = HostStartupFailureKind.Provider;
            acquired = await open(provider, snapshot, token).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The provider returned no acquisition.");
            var execution = dispatcher is CheckedTargetedDispatcher bound
                ? routes.Values.Select(route => route.CreateTargetedExecution(acquired.Instance, bound))
                    .ToFrozenDictionary(route => route.TargetId, StringComparer.Ordinal)
                : FrozenDictionary<string, CheckedTargetedExecution>.Empty;
            var ready = new ReadyRegistry(routes, acquired.Instance, dispatcher, execution, subscriptions, schedules);

            lock (gate)
            {
                token.ThrowIfCancellationRequested();
                if (shutdown is not null) throw new OperationCanceledException();
                providerOwner = acquired;
                registry = ready;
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

    private static FrozenDictionary<string, CheckedHostRegistration<TResource>>? FreezeRoutes(
        object provider, IReadOnlyList<CheckedHostRegistration<TResource>>? declarations, bool hasDispatcher)
    {
        if (declarations is not { Count: > 0 } || !typeof(TResource).IsInterface) return null;
        var routes = new Dictionary<string, CheckedHostRegistration<TResource>>(StringComparer.Ordinal);
        // Settings precede the shared provider. Each default and each
        // candidate with an interface dependency uses that provider slot.
        List<int[]> dependencies = [[], [0]];
        var resourceInterface = declarations[0]?.ResourceInterface;
        foreach (var declaration in declarations)
        {
            if (declaration is null || string.IsNullOrWhiteSpace(declaration.Target) ||
                string.IsNullOrWhiteSpace(declaration.ResourceInterface) || declaration.ResourceInterface != resourceInterface ||
                !ReferenceEquals(declaration.Provider, provider) || declaration.Freeze(hasDispatcher) is not { } route ||
                !routes.TryAdd(route.Target, route))
                return null;
            dependencies.Add([1]);
            foreach (var candidate in route.Specializations)
                dependencies.Add(candidate.ResourceTypes.Count == 0 ? [] : [1]);
        }
        return HostDependencyGraph.TryCreate(dependencies, out _, out _)
            ? routes.ToFrozenDictionary(StringComparer.Ordinal) : null;
    }

    private static FrozenDictionary<string, FrozenHostSubscription>? FreezeSubscriptions(
        IEnumerable<CheckedHostRegistration<TResource>> routes)
    {
        var subscriptions = new Dictionary<string, FrozenHostSubscription>(StringComparer.Ordinal);
        var byType = new Dictionary<Type, (string Id, JsonContractIdentity Identity)>();
        var byContractId = new Dictionary<string, Type>(StringComparer.Ordinal);
        foreach (var route in routes)
        {
            if (route.Subscriptions.Count == 0) continue;
            if (route.SubscriptionContract is not { } contract) return null;

            // Each message type has one contract per host. An identity also
            // cannot silently alias another checked message type.
            var message = route.Subscriptions[0].MessageType;
            if (!byType.TryAdd(message, contract))
            {
                var current = byType[message];
                if (current.Id != contract.Id || !current.Identity.Matches(contract.Identity.Bytes)) return null;
            }
            if (!byContractId.TryAdd(contract.Id, message) && byContractId[contract.Id] != message) return null;
            foreach (var declaration in route.Subscriptions)
                if (!subscriptions.TryAdd(declaration.Id, new(declaration, contract.Id, contract.Identity)))
                    return null;
        }
        return subscriptions.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static FrozenDictionary<string, FrozenHostSchedule>? FreezeSchedules(
        FrozenDictionary<string, CheckedHostRegistration<TResource>> routes, IActorDispatcher? dispatcher,
        CheckedHostScheduleSet? set, CancellationToken cancellationToken)
    {
        if (set is null) return FrozenDictionary<string, FrozenHostSchedule>.Empty;
        if (dispatcher is not CheckedTargetedDispatcher targeted || targeted.ApplicationId != set.ApplicationId ||
            !targeted.UsesStore(set.Store))
            return null;

        var schedules = new Dictionary<string, FrozenHostSchedule>(StringComparer.Ordinal);
        foreach (var declaration in set.Declarations.ToArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (declaration is null || declaration.ActivatedAt.Offset != TimeSpan.Zero ||
                declaration.RecoveryPolicy is null || !routes.TryGetValue(declaration.Target, out var route) ||
                targeted.FindRoute(declaration.Target) is not { } binding)
                return null;
            CheckedTargetedIdentity.Validate(declaration.Name);
            CheckedTargetedIdentity.Validate(declaration.Revision);
            if (schedules.ContainsKey(declaration.Name) ||
                route.PrepareSchedule(set.ApplicationId, declaration, binding) is not { } prepared)
                return null;
            schedules.Add(declaration.Name, prepared);
        }
        return schedules.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private bool IsStopping()
    {
        lock (gate) return shutdown is not null;
    }

    internal async Task<AttemptObservation<TResult>?> TryRunRouteAsync<TMessage, TResult>(string target, TMessage message,
        CancellationToken cancellationToken = default)
    {
        CheckedHostDeclaration<TResource, TMessage, TResult> route;
        ReadyRegistry ready;
        lock (gate)
        {
            if (registry is not { } current || current.Routes.GetValueOrDefault(target) is not
                CheckedHostDeclaration<TResource, TMessage, TResult> { IsDefaultOnly: true } typed) return null;
            route = typed;
            ready = current;
            activeAttempts++;
        }
        try
        {
            return await route.ObserveDefault(ready.Resource, ready.Dispatcher, message, cancellationToken).ConfigureAwait(false);
        }
        finally { LeaveAdmission(); }
    }

    internal async Task<T> TryRunTargetedAsync<T>(ITargetedIntakeStore store,
        Func<FrozenDictionary<string, CheckedTargetedExecution>, Task<T>> execute, T unavailable)
    {
        FrozenDictionary<string, CheckedTargetedExecution> execution;
        lock (gate)
        {
            if (registry is not { Dispatcher: CheckedTargetedDispatcher dispatcher } ready ||
                !dispatcher.UsesStore(store)) return unavailable;
            execution = ready.TargetedExecution;
            activeAttempts++;
        }
        try { return await execute(execution).ConfigureAwait(false); }
        finally { LeaveAdmission(); }
    }

    bool ICheckedHostAdmission.TryRun(Action submit)
    {
        lock (gate)
        {
            if (registry?.Dispatcher is not CheckedTargetedDispatcher) return false;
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

internal sealed class CheckedApplicationHost<TResource, TMessage, TResult> : CheckedApplicationHost<TResource>
    where TResource : class
{
    internal async Task<HostStartupFailure?> StartAsync<TProvider>(TProvider provider,
        Func<TProvider, CheckedHostDeclaration<TResource, TMessage, TResult>> configure,
        ConfigurationRegistration settings, string? profile, IEnumerable<KeyValuePair<string, string>> capturedSettings,
        Func<TProvider, JsonScalarRecord, CancellationToken, ValueTask<OpenedHostProvider<TResource>>> open,
        CancellationToken cancellationToken = default, IActorDispatcher? dispatcher = null) where TProvider : class
    {
        ArgumentNullException.ThrowIfNull(configure);
        return await StartRoutesAsync(provider, recipe => [configure(recipe)], settings, profile, capturedSettings,
            open, cancellationToken, dispatcher).ConfigureAwait(false);
    }

    internal CheckedSelection Select(string target, TMessage message) => SelectRoute<TMessage, TResult>(target, message);

    internal Task<AttemptObservation<TResult>?> TryRunAsync(string target, TMessage message,
        CancellationToken cancellationToken = default) => TryRunRouteAsync<TMessage, TResult>(target, message, cancellationToken);
}
