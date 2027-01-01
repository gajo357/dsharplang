namespace DSharp.Runtime.Sqlite;

// Delivery claims and exits share the SQLite transactions with targeted work.
internal sealed class ActorSqlitePublicationOwnership(
    string path, string applicationId, TimeSpan leasePeriod, TimeProvider clock,
    Action? afterClaimCommit = null, Action? afterOutcomeCommit = null)
{
    private readonly ActorSqliteTargetedOwnership ownership =
        new(path, applicationId, leasePeriod, clock, afterClaimCommit,
            afterOutcomeCommit: afterOutcomeCommit, publicationDelivery: true);

    internal IReadOnlyList<string> ReadEligibleInvocations(int limit) => ownership.ReadEligibleInvocations(limit);

    internal ActorSqliteClaim? Claim(string invocationId) => ownership.Claim(invocationId);

    internal ActorSqliteLease? ObserveRunning(string invocationId) => ownership.ObserveRunning(invocationId);

    internal ActorSqliteClaim? ReconcileClaim(ActorSqliteClaimUncertainException uncertain) => ownership.ReconcileClaim(uncertain);

    internal ActorSqliteLease? Renew(ActorSqliteLease observed) => ownership.Renew(observed);

    internal bool RecoverExpired(ActorSqliteLease observed, TimeSpan? retryDelay = null) =>
        ownership.RecoverExpired(observed, retryDelay);

    internal IReadOnlyList<string> RecoverExpiredBatch(int limit, CancellationToken cancellationToken = default) =>
        ownership.RecoverExpiredBatch(limit, cancellationToken);

    internal bool Complete<TResult>(ActorSqliteLease lease, TargetedJsonContract<TResult> contract, TResult result) =>
        ownership.Complete(lease, contract, result);

    internal bool ReportFault<TResult>(ActorSqliteLease lease, AttemptObservation<TResult> attempt) =>
        ownership.ReportExecutionFault(lease, attempt, cancelled: false);

    internal ActorSqliteAttemptExit? ReadExit(ActorSqliteLease lease) => ownership.ReadExit(lease);
}
