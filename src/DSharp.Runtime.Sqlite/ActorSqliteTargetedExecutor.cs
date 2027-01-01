using System.Collections.Frozen;

namespace DSharp.Runtime.Sqlite;

internal enum ActorSqliteExecutionStatus { HostUnavailable, NotClaimed, OwnershipLost, Blocked, Exited }

internal sealed record ActorSqliteExecutionResult(ActorSqliteExecutionStatus Status,
    ActorSqliteAttemptExit? Exit = null, ActorSqliteExecutionBlock? Block = null);

internal abstract class ActorSqliteInvocationExecutor<TResource> where TResource : class
{
    private readonly CheckedApplicationHost<TResource> host;
    private readonly bool publicationDelivery;
    protected ActorSqliteTargetedIntake Intake { get; }
    protected ActorSqliteTargetedOwnership Ownership { get; }

    protected ActorSqliteInvocationExecutor(CheckedApplicationHost<TResource> host,
        ActorSqliteTargetedIntake intake, TimeSpan leasePeriod, bool publicationDelivery)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(intake);
        this.host = host;
        Intake = intake;
        this.publicationDelivery = publicationDelivery;
        Ownership = intake.OpenOwnership(leasePeriod, publicationDelivery);
    }

    internal Task<ActorSqliteExecutionResult> TryRunAsync(string invocationId, CancellationToken cancellationToken = default)
        => RunBoundAsync(execution => RunAsync(execution, invocationId, cancellationToken),
            new ActorSqliteExecutionResult(ActorSqliteExecutionStatus.HostUnavailable));

    internal ActorSqliteExecutionBlock? ReadBlock(string invocationId) => Ownership.ReadBlock(invocationId);

    internal Task<bool> TryReleaseBlockAsync(string invocationId, string blockId) => RunBoundAsync(execution =>
    {
        var block = Ownership.ReadBlock(invocationId);
        return Task.FromResult(block is not null && block.Id == blockId &&
            ResolveAttempt(execution, block.Work, out _) is null && Ownership.ReleaseBlock(block));
    }, unavailable: false);

    protected Task<TResult> RunBoundAsync<TResult>(
        Func<FrozenDictionary<string, CheckedTargetedExecution>, Task<TResult>> execute, TResult unavailable) =>
        host.TryRunTargetedAsync(Intake, execute, unavailable);

    protected async Task<ActorSqliteExecutionResult> RunAsync(FrozenDictionary<string, CheckedTargetedExecution> execution,
        string invocationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ActorSqliteClaim? claim;
        try { claim = Ownership.Claim(invocationId); }
        catch (ActorSqliteClaimUncertainException uncertain) { claim = Ownership.ReconcileClaim(uncertain); }
        if (claim is null)
            // Publication lease recovery is explicit so a survivor can requeue the same delivery.
            return !publicationDelivery && Ownership.RecoverExecutionExpiry(invocationId) is { } expiry
                ? new(ActorSqliteExecutionStatus.Exited, expiry) : new(ActorSqliteExecutionStatus.NotClaimed);

        if (ResolveAttempt(execution, claim.Work, out var observe) is { } reason)
        {
            var block = Ownership.Block(claim, reason);
            return block is null ? new(ActorSqliteExecutionStatus.OwnershipLost) : new(ActorSqliteExecutionStatus.Blocked, Block: block);
        }

        var attempt = await observe!(claim.Work.Payload, cancellationToken).ConfigureAwait(false);
        var lease = claim.Lease;
        try
        {
            var applied = attempt.HasResult ? Ownership.CompleteEncoded(lease, attempt.Result)
                : Ownership.ReportExecutionFault(lease, attempt, cancellationToken.IsCancellationRequested);
            if (!applied) return new(ActorSqliteExecutionStatus.OwnershipLost);
        }
        catch (ActorSqliteOutcomeUncertainException)
        {
            var retained = Ownership.ReadExit(lease);
            if (retained is null) throw;
            return new(ActorSqliteExecutionStatus.Exited, retained);
        }
        var exit = Ownership.ReadExit(lease)
            ?? throw new InvalidOperationException("The committed attempt exit is unavailable.");
        return new(ActorSqliteExecutionStatus.Exited, exit);
    }

    private static BlockReason? ResolveAttempt(FrozenDictionary<string, CheckedTargetedExecution> execution,
        ActorSqlitePinnedWork work, out CheckedTargetedAttempt? observe)
    {
        observe = null;
        if (!execution.TryGetValue(work.RequestedActorId, out var route) ||
            !route.Implementations.TryGetValue(work.SelectedActorId, out var selected)) return BlockReason.ImplementationUnavailable;
        var metadata = work.Contract;
        var compatible = work.PublicationId is null
            ? route.ContractMetadata.Span.SequenceEqual(metadata)
            : route.InputContract.Matches(metadata);
        if (!route.CanDecode || !compatible) return BlockReason.Incompatible;
        observe = selected;
        return null;
    }
}

internal class ActorSqliteTargetedExecutor<TResource>(
    CheckedApplicationHost<TResource> host, ActorSqliteTargetedIntake intake, TimeSpan leasePeriod)
    : ActorSqliteInvocationExecutor<TResource>(host, intake, leasePeriod, publicationDelivery: false) where TResource : class;

internal sealed class ActorSqlitePublicationExecutor<TResource>(
    CheckedApplicationHost<TResource> host, ActorSqliteTargetedIntake intake, TimeSpan leasePeriod)
    : ActorSqliteInvocationExecutor<TResource>(host, intake, leasePeriod, publicationDelivery: true) where TResource : class
{
    // A null result means the host did not admit the pass. A candidate still
    // has to claim its own attempt when another host saw the same snapshot.
    internal Task<ActorSqlitePublicationPass?> RunPassAsync(int expansionLimit, int executionLimit,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expansionLimit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(executionLimit);
        cancellationToken.ThrowIfCancellationRequested();
        return RunBoundAsync<ActorSqlitePublicationPass?>(
            async execution => await ProcessAsync(execution, expansionLimit, executionLimit, cancellationToken)
                .ConfigureAwait(false), unavailable: null);
    }

    internal Task<ActorSqlitePublicationRecoveryPass?> RunRecoveryPassAsync(int recoveryLimit, int expansionLimit,
        int executionLimit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(recoveryLimit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expansionLimit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(executionLimit);
        cancellationToken.ThrowIfCancellationRequested();
        return RunBoundAsync<ActorSqlitePublicationRecoveryPass?>(async execution =>
        {
            var recovered = Ownership.RecoverExpiredBatch(recoveryLimit, cancellationToken);
            var processed = await ProcessAsync(execution, expansionLimit, executionLimit, cancellationToken)
                .ConfigureAwait(false);
            return new(recovered, processed);
        }, unavailable: null);
    }

    private async Task<ActorSqlitePublicationPass> ProcessAsync(FrozenDictionary<string, CheckedTargetedExecution> execution,
        int expansionLimit, int executionLimit, CancellationToken cancellationToken)
    {
        var expanded = Intake.ExpandPendingPublications(expansionLimit, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var candidates = Ownership.ReadEligibleInvocations(executionLimit);
        var attempts = new List<ActorSqlitePublicationAttempt>(candidates.Count);
        foreach (var invocation in candidates)
        {
            var result = await RunAsync(execution, invocation, cancellationToken).ConfigureAwait(false);
            attempts.Add(new(invocation, result));
        }
        return new(expanded, attempts.AsReadOnly());
    }
}

internal sealed record ActorSqlitePublicationAttempt(string InvocationId, ActorSqliteExecutionResult Result);

internal sealed record ActorSqlitePublicationPass(IReadOnlyList<Guid> ExpandedInvocations,
    IReadOnlyList<ActorSqlitePublicationAttempt> Attempts);

internal sealed record ActorSqlitePublicationRecoveryPass(IReadOnlyList<string> RecoveredInvocations,
    ActorSqlitePublicationPass Processed);

internal sealed class ActorSqliteTargetedExecutor<TResource, TMessage, TResult>(
    CheckedApplicationHost<TResource, TMessage, TResult> host, ActorSqliteTargetedIntake intake, TimeSpan leasePeriod)
    : ActorSqliteTargetedExecutor<TResource>(host, intake, leasePeriod) where TResource : class;
