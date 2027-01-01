using System.Collections.Frozen;
using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

internal sealed record ActorSqliteLease(string InvocationId, string AttemptId, string Token, long UntilUtcTicks);
internal sealed record ActorSqliteClaim(ActorSqlitePinnedWork Work, ActorSqliteLease Lease);

internal sealed class ActorSqliteClaimUncertainException(ActorSqliteLease candidate, Exception cause)
    : Exception("The SQLite claim acknowledgement is uncertain. Reconcile the owner before starting work.", cause)
{
    internal ActorSqliteLease Candidate { get; } = candidate;
}

internal sealed partial class ActorSqliteTargetedOwnership
{
    private const string EligibleInvocation = """
        l.application_id = $app
        AND (i.source_publication_id IS NOT NULL) = $publicationDelivery
        AND l.state = 'eligible' AND l.eligible_at_utc_ticks <= $now AND l.cancellation_requested = 0
        AND l.attempt_id IS NULL AND l.block_id IS NULL
        """;

    private readonly string path;
    private readonly string applicationId;
    private readonly TimeSpan leasePeriod;
    private readonly TimeProvider clock;
    private readonly Action? afterClaimCommit;
    private readonly Action? beforeOutcomeCommit;
    private readonly Action? afterOutcomeCommit;
    private readonly FrozenDictionary<string, ActorSqliteRetryPolicy> retryPolicies;
    private readonly bool publicationDelivery;

    internal ActorSqliteTargetedOwnership(string path, string applicationId, TimeSpan leasePeriod,
        TimeProvider clock, Action? afterClaimCommit = null, Action? beforeOutcomeCommit = null,
        Action? afterOutcomeCommit = null, FrozenDictionary<string, ActorSqliteRetryPolicy>? retryPolicies = null,
        bool publicationDelivery = false)
    {
        if (leasePeriod <= TimeSpan.Zero || leasePeriod == TimeSpan.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(leasePeriod), "A finite positive lease period is required.");
        ArgumentNullException.ThrowIfNull(clock);
        this.path = path;
        this.applicationId = applicationId;
        this.leasePeriod = leasePeriod;
        this.clock = clock;
        this.afterClaimCommit = afterClaimCommit;
        this.beforeOutcomeCommit = beforeOutcomeCommit;
        this.afterOutcomeCommit = afterOutcomeCommit;
        this.retryPolicies = retryPolicies ?? FrozenDictionary<string, ActorSqliteRetryPolicy>.Empty;
        this.publicationDelivery = publicationDelivery;
        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        ActorSqliteApplicationBinding.EnableOwnership(connection, applicationId);
    }

    // A discovery snapshot does not reserve work. Claim rechecks eligibility
    // under the write lock before assigning the attempt and its owner.
    internal IReadOnlyList<string> ReadEligibleInvocations(int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        return Transact<IReadOnlyList<string>>((connection, transaction, now) =>
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"""
                SELECT l.invocation_id FROM actor_invocation_lifecycle AS l
                JOIN actor_invocations AS i USING (application_id, invocation_id)
                WHERE {EligibleInvocation}
                ORDER BY l.eligible_at_utc_ticks, l.invocation_id
                LIMIT $limit
                """;
            command.Parameters.AddWithValue("$app", applicationId);
            command.Parameters.AddWithValue("$publicationDelivery", publicationDelivery);
            command.Parameters.AddWithValue("$now", now);
            command.Parameters.AddWithValue("$limit", limit);
            using var rows = command.ExecuteReader();
            var candidates = new List<string>();
            while (rows.Read()) candidates.Add(rows.GetString(0));
            return candidates.AsReadOnly();
        });
    }

    internal IReadOnlyList<string> RecoverExpiredBatch(int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        cancellationToken.ThrowIfCancellationRequested();
        var recovered = new List<string>();
        foreach (var observed in ReadExpiredLeases(limit))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (!RecoverExpired(observed)) continue;
            }
            catch (ActorSqliteOutcomeUncertainException) when (ReadExit(observed) is not null)
            {
                // The exact attempt's retained exit confirms the committed recovery.
            }
            recovered.Add(observed.InvocationId);
        }
        return recovered.AsReadOnly();
    }

    private IReadOnlyList<ActorSqliteLease> ReadExpiredLeases(int limit)
    {
        return Transact<IReadOnlyList<ActorSqliteLease>>((connection, transaction, now) =>
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT l.invocation_id, l.attempt_id, l.token_id, l.lease_until_utc_ticks
                FROM actor_invocation_lifecycle AS l
                JOIN actor_invocations AS i USING (application_id, invocation_id)
                WHERE l.application_id = $app AND l.state = 'running'
                  AND (i.source_publication_id IS NOT NULL) = $publicationDelivery
                  AND l.lease_until_utc_ticks <= $now
                ORDER BY l.lease_until_utc_ticks, l.invocation_id
                LIMIT $limit
                """;
            command.Parameters.AddWithValue("$app", applicationId);
            command.Parameters.AddWithValue("$publicationDelivery", publicationDelivery);
            command.Parameters.AddWithValue("$now", now);
            command.Parameters.AddWithValue("$limit", limit);
            using var rows = command.ExecuteReader();
            var leases = new List<ActorSqliteLease>();
            while (rows.Read())
                leases.Add(new(rows.GetString(0), rows.GetString(1), rows.GetString(2), rows.GetInt64(3)));
            return leases.AsReadOnly();
        });
    }

    internal ActorSqliteClaim? Claim(string invocationId)
    {
        CheckedTargetedIdentity.Validate(invocationId);
        ActorSqliteLease? committing = null;
        try
        {
            ActorSqliteClaim? claim;
            using (var connection = ActorSqliteDatabase.OpenBound(path, applicationId))
            using (var transaction = connection.BeginTransaction(deferred: false))
            {
                var now = ActorSqliteOwnershipClock.Observe(connection, transaction, clock);
                claim = ClaimWithin(connection, transaction, invocationId, now);
                committing = claim?.Lease;
                transaction.Commit();
            }
            if (claim is not null) afterClaimCommit?.Invoke();
            return claim;
        }
        catch (Exception error) when (committing is not null)
        {
            throw new ActorSqliteClaimUncertainException(committing, error);
        }
    }

    private ActorSqliteClaim? ClaimWithin(SqliteConnection connection, SqliteTransaction transaction, string invocationId, long now)
    {
        // Read only the requested row. The immediate transaction serializes other claimers.
        using var command = ForInvocation(connection, transaction, invocationId);
        command.CommandText = $"""
            SELECT 1 FROM actor_invocation_lifecycle AS l
            JOIN actor_invocations AS i USING (application_id, invocation_id)
            WHERE l.invocation_id = $invocation AND {EligibleInvocation}
            """;
        command.Parameters.AddWithValue("$now", now);
        command.Parameters.AddWithValue("$publicationDelivery", publicationDelivery);
        if (command.ExecuteScalar() is null) return null;

        var work = ReadPinnedWork(connection, transaction, invocationId);
        var attemptId = Guid.NewGuid().ToString("D");
        // The attempt key enforces uniqueness in SQLite. Include it in the separate token.
        var lease = new ActorSqliteLease(invocationId, attemptId, $"{attemptId}:{Guid.NewGuid():D}",
            ActorSqliteOwnershipClock.Deadline(now, leasePeriod));
        command.CommandText = """
            INSERT INTO actor_attempts (application_id, invocation_id, attempt_id) VALUES ($app, $invocation, $attempt);
            UPDATE actor_invocation_lifecycle SET state = 'running', eligible_at_utc_ticks = NULL,
                attempt_id = $attempt, token_id = $token, lease_until_utc_ticks = $until
            WHERE application_id = $app AND invocation_id = $invocation;
            """;
        BindLease(command, lease);
        RequireChanges(command, 2);
        return new(work, lease);
    }

    // Recovery uses this snapshot to compare the recorded owner and deadline.
    internal ActorSqliteLease? ObserveRunning(string invocationId)
    {
        CheckedTargetedIdentity.Validate(invocationId);
        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        return ReadRunning(connection, null, invocationId)?.Lease;
    }

    internal ActorSqliteClaim? ReconcileClaim(ActorSqliteClaimUncertainException uncertain)
    {
        ArgumentNullException.ThrowIfNull(uncertain);
        var candidate = uncertain.Candidate;
        return Transact<ActorSqliteClaim?>((connection, transaction, now) =>
        {
            var current = ReadRunning(connection, transaction, candidate.InvocationId);
            if (current is null || current.Value.Cancelled || current.Value.Lease != candidate || now >= candidate.UntilUtcTicks)
                return null;
            return new(ReadPinnedWork(connection, transaction, candidate.InvocationId), candidate);
        });
    }

    internal ActorSqliteLease? Renew(ActorSqliteLease observed)
    {
        ValidateObservation(observed);
        return Transact<ActorSqliteLease?>((connection, transaction, now) =>
        {
            var current = ReadRunning(connection, transaction, observed.InvocationId);
            if (current is null || current.Value.Cancelled || current.Value.Lease != observed || now >= observed.UntilUtcTicks)
                return null;
            var deadline = ActorSqliteOwnershipClock.Deadline(now, leasePeriod);
            if (deadline <= observed.UntilUtcTicks) return null;

            using var command = ForInvocation(connection, transaction, observed.InvocationId);
            command.CommandText = """
                UPDATE actor_invocation_lifecycle SET lease_until_utc_ticks = $deadline
                WHERE application_id = $app AND invocation_id = $invocation
                """;
            command.Parameters.AddWithValue("$deadline", deadline);
            RequireChanges(command, 1);
            return observed with { UntilUtcTicks = deadline };
        });
    }

    internal bool RecoverExpired(ActorSqliteLease observed, TimeSpan? retryDelay = null)
        => RecoverExpired(observed, retryDelay, retainUnconfiguredExit: false);

    internal ActorSqliteAttemptExit? RecoverExecutionExpiry(string invocationId)
    {
        var observed = ObserveRunning(invocationId);
        if (observed is null) return null;
        try
        {
            if (!RecoverExpired(observed, null, retainUnconfiguredExit: true)) return null;
        }
        catch (ActorSqliteOutcomeUncertainException)
        {
            var retained = ReadExit(observed);
            if (retained is null) throw;
            return retained;
        }
        return ReadExit(observed) ?? throw new InvalidOperationException("The committed targeted expiry is unavailable.");
    }

    private bool RecoverExpired(ActorSqliteLease observed, TimeSpan? retryDelay, bool retainUnconfiguredExit)
    {
        ValidateObservation(observed);
        if (retryDelay < TimeSpan.Zero || retryDelay == TimeSpan.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(retryDelay), "A finite nonnegative retry delay is required.");
        var committing = false;
        try
        {
            using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
            using var transaction = connection.BeginTransaction(deferred: false);
            var now = ActorSqliteOwnershipClock.Observe(connection, transaction, clock);
            var current = ReadRunning(connection, transaction, observed.InvocationId);
            if (current is null || current.Value.Lease != observed || now < observed.UntilUtcTicks)
            {
                transaction.Commit();
                return false;
            }

            using var command = ForInvocation(connection, transaction, observed.InvocationId);
            var policy = ActorSqliteRetryStore.Read(command);
            var retainExit = policy is not null || retainUnconfiguredExit;
            if (!retainExit && current.Value.Cancelled)
            {
                transaction.Commit();
                return false;
            }

            BindLease(command, observed);
            long? eligibleAt = null;
            if (!current.Value.Cancelled)
            {
                if (policy is not null) eligibleAt = ActorSqliteRetryStore.NextEligibility(command, policy, now);
                else if (retryDelay is { } delay) eligibleAt = ActorSqliteOwnershipClock.Deadline(now, delay);
            }
            if (retainExit)
                WriteExit(command, [], "dsharp-runtime-fault-1"u8.ToArray(), new(new("lease_expired", [], []), []));

            if (eligibleAt is { } next) ReleaseForRetry(command, next, "lease_expired");
            else SetTerminal(command, current.Value.Cancelled ? "cancelled" : "failed_lease_expired");
            if (retainExit) beforeOutcomeCommit?.Invoke();
            committing = retainExit;
            transaction.Commit();
            if (retainExit) afterOutcomeCommit?.Invoke();
            return true;
        }
        catch (Exception error) when (committing)
        {
            throw new ActorSqliteOutcomeUncertainException(observed, error);
        }
    }

    private T Transact<T>(Func<SqliteConnection, SqliteTransaction, long, T> transition)
    {
        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: false);
        var now = ActorSqliteOwnershipClock.Observe(connection, transaction, clock);
        var result = transition(connection, transaction, now);
        transaction.Commit();
        return result;
    }

    private (ActorSqliteLease Lease, bool Cancelled)? ReadRunning(SqliteConnection connection,
        SqliteTransaction? transaction, string invocationId)
    {
        using var command = ForInvocation(connection, transaction, invocationId);
        command.CommandText = """
            SELECT l.attempt_id, l.token_id, l.lease_until_utc_ticks, l.cancellation_requested
            FROM actor_invocation_lifecycle AS l JOIN actor_invocations AS i USING (application_id, invocation_id)
            WHERE l.application_id = $app AND l.invocation_id = $invocation AND l.state = 'running'
              AND (i.source_publication_id IS NOT NULL) = $publicationDelivery
            """;
        command.Parameters.AddWithValue("$publicationDelivery", publicationDelivery);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        return (new(invocationId, reader.GetString(0), reader.GetString(1), reader.GetInt64(2)), reader.GetBoolean(3));
    }

    private ActorSqlitePinnedWork ReadPinnedWork(SqliteConnection connection, SqliteTransaction transaction, string invocationId) =>
        ActorSqlitePinnedWorkReader.Read(connection, transaction, applicationId, invocationId)
        ?? throw new InvalidOperationException("The invocation is missing its committed input.");

    private SqliteCommand ForInvocation(SqliteConnection connection, SqliteTransaction? transaction, string invocationId)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.Parameters.AddWithValue("$app", applicationId);
        command.Parameters.AddWithValue("$invocation", invocationId);
        return command;
    }

    private static void BindLease(SqliteCommand command, ActorSqliteLease lease)
    {
        command.Parameters.AddWithValue("$attempt", lease.AttemptId);
        command.Parameters.AddWithValue("$token", lease.Token);
        command.Parameters.AddWithValue("$until", lease.UntilUtcTicks);
    }

    private static void ValidateObservation(ActorSqliteLease observed)
    {
        ArgumentNullException.ThrowIfNull(observed);
        CheckedTargetedIdentity.Validate(observed.InvocationId);
        CheckedTargetedIdentity.Validate(observed.AttemptId);
        CheckedTargetedIdentity.Validate(observed.Token);
        if (observed.UntilUtcTicks < 0 || observed.UntilUtcTicks > DateTimeOffset.MaxValue.UtcTicks)
            throw new ArgumentOutOfRangeException(nameof(observed), "The lease deadline is outside the provider UTC clock range.");
    }

    private static void RequireChanges(SqliteCommand command, int expected)
    {
        if (command.ExecuteNonQuery() != expected)
            throw new InvalidOperationException("The SQLite ownership transition did not update the expected rows.");
    }
}
