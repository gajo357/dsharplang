using System.Collections.Frozen;

namespace DSharp.Runtime.Sqlite;

internal enum ActorSqliteExecutionStatus { HostUnavailable, NotClaimed, OwnershipLost, Blocked, Exited }

internal sealed record ActorSqliteExecutionResult(ActorSqliteExecutionStatus Status,
    ActorSqliteAttemptExit? Exit = null, ActorSqliteExecutionBlock? Block = null);

internal class ActorSqliteTargetedExecutor<TResource> where TResource : class
{
    private readonly CheckedApplicationHost<TResource> host;
    private readonly ActorSqliteTargetedIntake intake;
    private readonly ActorSqliteTargetedOwnership ownership;

    internal ActorSqliteTargetedExecutor(CheckedApplicationHost<TResource> host,
        ActorSqliteTargetedIntake intake, TimeSpan leasePeriod)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(intake);
        this.host = host;
        this.intake = intake;
        ownership = intake.OpenOwnership(leasePeriod);
    }

    internal Task<ActorSqliteExecutionResult> TryRunAsync(string invocationId, CancellationToken cancellationToken = default)
        => host.TryRunTargetedAsync(intake, execution => RunAsync(execution, invocationId, cancellationToken),
            new ActorSqliteExecutionResult(ActorSqliteExecutionStatus.HostUnavailable));

    internal ActorSqliteExecutionBlock? ReadBlock(string invocationId) => ownership.ReadBlock(invocationId);

    internal Task<bool> TryReleaseBlockAsync(string invocationId, string blockId) => host.TryRunTargetedAsync(intake, execution =>
    {
        var block = ownership.ReadBlock(invocationId);
        return Task.FromResult(block is not null && block.Id == blockId &&
            ResolveAttempt(execution, block.Work, out _) is null && ownership.ReleaseBlock(block));
    }, unavailable: false);

    private async Task<ActorSqliteExecutionResult> RunAsync(FrozenDictionary<string, CheckedTargetedExecution> execution,
        string invocationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ActorSqliteClaim? claim;
        try { claim = ownership.Claim(invocationId); }
        catch (ActorSqliteClaimUncertainException uncertain) { claim = ownership.ReconcileClaim(uncertain); }
        if (claim is null)
            return ownership.RecoverConfiguredExpiry(invocationId) is { } expiry
                ? new(ActorSqliteExecutionStatus.Exited, expiry) : new(ActorSqliteExecutionStatus.NotClaimed);

        if (ResolveAttempt(execution, claim.Work, out var observe) is { } reason)
        {
            var block = ownership.Block(claim, reason);
            return block is null ? new(ActorSqliteExecutionStatus.OwnershipLost) : new(ActorSqliteExecutionStatus.Blocked, Block: block);
        }

        var attempt = await observe!(claim.Work.Payload, cancellationToken).ConfigureAwait(false);
        var lease = claim.Lease;
        try
        {
            var applied = attempt.HasResult ? ownership.CompleteEncoded(lease, attempt.Result)
                : ownership.ReportExecutionFault(lease, attempt, cancellationToken.IsCancellationRequested);
            if (!applied) return new(ActorSqliteExecutionStatus.OwnershipLost);
        }
        catch (ActorSqliteOutcomeUncertainException)
        {
            var retained = ownership.ReadExit(lease);
            if (retained is null) throw;
            return new(ActorSqliteExecutionStatus.Exited, retained);
        }
        var exit = ownership.ReadExit(lease)
            ?? throw new InvalidOperationException("The committed targeted exit is unavailable.");
        return new(ActorSqliteExecutionStatus.Exited, exit);
    }

    private static BlockReason? ResolveAttempt(FrozenDictionary<string, CheckedTargetedExecution> execution,
        ActorSqlitePinnedWork work, out CheckedTargetedAttempt? observe)
    {
        observe = null;
        if (!execution.TryGetValue(work.RequestedActorId, out var route) ||
            !route.Implementations.TryGetValue(work.SelectedActorId, out var selected)) return BlockReason.ImplementationUnavailable;
        if (!route.CanDecode || !route.ContractMetadata.Span.SequenceEqual(work.Contract)) return BlockReason.Incompatible;
        observe = selected;
        return null;
    }
}

internal sealed class ActorSqliteTargetedExecutor<TResource, TMessage, TResult>(
    CheckedApplicationHost<TResource, TMessage, TResult> host, ActorSqliteTargetedIntake intake, TimeSpan leasePeriod)
    : ActorSqliteTargetedExecutor<TResource>(host, intake, leasePeriod) where TResource : class;
