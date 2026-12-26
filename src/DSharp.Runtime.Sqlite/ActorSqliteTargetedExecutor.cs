namespace DSharp.Runtime.Sqlite;

internal enum ActorSqliteExecutionStatus { HostUnavailable, NotClaimed, OwnershipLost, Blocked, Exited }

internal sealed record ActorSqliteExecutionResult(ActorSqliteExecutionStatus Status,
    ActorSqliteAttemptExit? Exit = null, ActorSqliteExecutionBlock? Block = null);

internal sealed class ActorSqliteTargetedExecutor<TResource, TMessage, TResult> where TResource : class
{
    private readonly CheckedApplicationHost<TResource, TMessage, TResult> host;
    private readonly ActorSqliteTargetedIntake intake;
    private readonly ActorSqliteTargetedOwnership ownership;

    internal ActorSqliteTargetedExecutor(CheckedApplicationHost<TResource, TMessage, TResult> host,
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
            GetBlockReason(execution, block.Work) is null && ownership.ReleaseBlock(block));
    }, unavailable: false);

    private async Task<ActorSqliteExecutionResult> RunAsync(CheckedTargetedExecution<TMessage, TResult> execution,
        string invocationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ActorSqliteClaim? claim;
        try { claim = ownership.Claim(invocationId); }
        catch (ActorSqliteClaimUncertainException uncertain) { claim = ownership.ReconcileClaim(uncertain); }
        if (claim is null)
            return ownership.RecoverConfiguredExpiry(invocationId) is { } expiry
                ? new(ActorSqliteExecutionStatus.Exited, expiry) : new(ActorSqliteExecutionStatus.NotClaimed);

        if (GetBlockReason(execution, claim.Work) is { } reason)
        {
            var block = ownership.Block(claim, reason);
            return block is null ? new(ActorSqliteExecutionStatus.OwnershipLost) : new(ActorSqliteExecutionStatus.Blocked, Block: block);
        }

        var attempt = await ObserveAsync(execution, claim.Work, cancellationToken).ConfigureAwait(false);
        TargetedCompletion? completion = null;
        if (attempt.HasResult && attempt.CleanupException is null)
        {
            try { completion = new(execution.Route.Result.Encode(attempt.Result), execution.Route.Result.Metadata.Bytes); }
            catch (Exception) { attempt = new(false, default, null, new InvalidOperationException("The targeted result could not be encoded."), null); }
        }

        var lease = claim.Lease;
        try
        {
            var applied = completion is null ? ownership.ReportExecutionFault(lease, attempt, cancellationToken.IsCancellationRequested)
                : ownership.CompleteEncoded(lease, completion);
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

    private static BlockReason? GetBlockReason(CheckedTargetedExecution<TMessage, TResult> execution, ActorSqlitePinnedWork work)
    {
        if (!execution.Implementations.ContainsKey(work.SelectedActorId)) return BlockReason.ImplementationUnavailable;
        var route = execution.Route;
        if (work.RequestedActorId != route.TargetId || !route.Input.CanDecode ||
            !route.ContractMetadata.Span.SequenceEqual(work.Contract)) return BlockReason.Incompatible;
        return null;
    }

    private static Task<AttemptObservation<TResult>> ObserveAsync(CheckedTargetedExecution<TMessage, TResult> execution,
        ActorSqlitePinnedWork work, CancellationToken cancellationToken)
    {
        TMessage message;
        try { message = execution.Route.Input.Decode(work.Payload); }
        catch (Exception)
        {
            return Task.FromResult(new AttemptObservation<TResult>(false, default,
                new InvalidOperationException("The targeted input could not be decoded."), null, null));
        }
        return execution.Implementations[work.SelectedActorId](message, cancellationToken);
    }
}
