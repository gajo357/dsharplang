namespace DSharp.Runtime.Sqlite;

// Delivery claims share the SQLite lease transitions with targeted work.
// Outcome and executor operations stay out of this entry point.
internal sealed class ActorSqlitePublicationOwnership(
    string path, string applicationId, TimeSpan leasePeriod, TimeProvider clock, Action? afterClaimCommit = null)
{
    private readonly ActorSqliteTargetedOwnership ownership =
        new(path, applicationId, leasePeriod, clock, afterClaimCommit, publicationDelivery: true);

    internal ActorSqliteClaim? Claim(string invocationId) => ownership.Claim(invocationId);

    internal ActorSqliteLease? ObserveRunning(string invocationId) => ownership.ObserveRunning(invocationId);

    internal ActorSqliteClaim? ReconcileClaim(ActorSqliteClaimUncertainException uncertain) => ownership.ReconcileClaim(uncertain);

    internal ActorSqliteLease? Renew(ActorSqliteLease observed) => ownership.Renew(observed);

    internal bool RecoverExpired(ActorSqliteLease observed, TimeSpan? retryDelay = null) =>
        ownership.RecoverExpired(observed, retryDelay);
}
