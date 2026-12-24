using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

internal sealed record ActorSqliteLease(string InvocationId, string AttemptId, string Token, long UntilUtcTicks);
internal sealed record ActorSqliteClaim(ActorSqlitePinnedWork Work, ActorSqliteLease Lease);

internal sealed class ActorSqliteClaimUncertainException(ActorSqliteLease candidate, Exception cause)
    : Exception("The SQLite claim acknowledgement is uncertain. Reconcile the owner before starting work.", cause)
{
    internal ActorSqliteLease Candidate { get; } = candidate;
}

internal sealed class ActorSqliteTargetedOwnership
{
    private readonly string path;
    private readonly string applicationId;
    private readonly TimeSpan leasePeriod;
    private readonly TimeProvider clock;
    private readonly Action? afterClaimCommit;

    internal ActorSqliteTargetedOwnership(string path, string applicationId, TimeSpan leasePeriod,
        TimeProvider clock, Action? afterClaimCommit = null)
    {
        if (leasePeriod <= TimeSpan.Zero || leasePeriod == TimeSpan.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(leasePeriod), "A finite positive lease period is required.");
        ArgumentNullException.ThrowIfNull(clock);
        this.path = path;
        this.applicationId = applicationId;
        this.leasePeriod = leasePeriod;
        this.clock = clock;
        this.afterClaimCommit = afterClaimCommit;
        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        ActorSqliteApplicationBinding.EnableOwnership(connection, applicationId);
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
        command.CommandText = """
            SELECT 1 FROM actor_invocation_lifecycle AS l
            JOIN actor_invocations AS i USING (application_id, invocation_id)
            WHERE l.application_id = $app AND l.invocation_id = $invocation AND i.submission_id IS NOT NULL
              AND l.state = 'eligible' AND l.eligible_at_utc_ticks <= $now AND l.cancellation_requested = 0
              AND l.attempt_id IS NULL AND l.block_id IS NULL
            """;
        command.Parameters.AddWithValue("$now", now);
        if (command.ExecuteScalar() is null) return null;

        var work = ReadTargetedWork(connection, transaction, invocationId);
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
            return new(ReadTargetedWork(connection, transaction, candidate.InvocationId), candidate);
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

    // A null delay selects the default terminal lease-expired result. The caller
    // computes any retry delay before entering this transaction.
    internal bool RecoverExpired(ActorSqliteLease observed, TimeSpan? retryDelay = null)
    {
        ValidateObservation(observed);
        if (retryDelay < TimeSpan.Zero || retryDelay == TimeSpan.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(retryDelay), "A finite nonnegative retry delay is required.");
        return Transact((connection, transaction, now) =>
        {
            var current = ReadRunning(connection, transaction, observed.InvocationId);
            if (current is null || current.Value.Cancelled || current.Value.Lease != observed || now < observed.UntilUtcTicks)
                return false;

            using var command = ForInvocation(connection, transaction, observed.InvocationId);
            if (retryDelay is not { } delay)
            {
                command.CommandText = """
                    UPDATE actor_invocation_lifecycle SET state = 'failed_lease_expired'
                    WHERE application_id = $app AND invocation_id = $invocation
                    """;
                RequireChanges(command, 1);
                return true;
            }

            var eligibleAt = ActorSqliteOwnershipClock.Deadline(now, delay);
            command.CommandText = """
                INSERT INTO actor_attempt_recoveries (application_id, invocation_id, ordinal, attempt_id,
                    token_id, lease_until_utc_ticks, eligible_at_utc_ticks, kind)
                VALUES ($app, $invocation, COALESCE((SELECT MAX(ordinal) FROM actor_attempt_recoveries
                    WHERE application_id = $app AND invocation_id = $invocation), -1) + 1,
                    $attempt, $token, $until, $eligibleAt, 'lease_expired');
                UPDATE actor_invocation_lifecycle SET state = 'eligible', eligibility_version = eligibility_version + 1,
                    eligible_at_utc_ticks = $eligibleAt, attempt_id = NULL, token_id = NULL, lease_until_utc_ticks = NULL
                WHERE application_id = $app AND invocation_id = $invocation;
                """;
            BindLease(command, observed);
            command.Parameters.AddWithValue("$eligibleAt", eligibleAt);
            RequireChanges(command, 2);
            return true;
        });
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
              AND i.submission_id IS NOT NULL
            """;
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        return (new(invocationId, reader.GetString(0), reader.GetString(1), reader.GetInt64(2)), reader.GetBoolean(3));
    }

    private ActorSqlitePinnedWork ReadTargetedWork(SqliteConnection connection, SqliteTransaction transaction, string invocationId) =>
        ActorSqlitePinnedWorkReader.Read(connection, transaction, applicationId, invocationId)
        ?? throw new InvalidOperationException("Targeted work is missing its committed input.");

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
