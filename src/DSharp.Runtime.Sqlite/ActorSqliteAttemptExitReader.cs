using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

internal enum ActorSqliteExitDisposition { Completed, Failed, Rescheduled, Cancelled }

internal sealed record ActorSqliteAttemptExit(ActorSqlitePinnedWork Work, ActorSqliteExitDisposition Disposition,
    TargetedCompletion? Completion, NormalizedFaultReport? Fault, long? EligibleAtUtcTicks);

internal sealed partial class ActorSqliteTargetedOwnership
{
    // Check only an exact attempt. For a rescheduled attempt, the committed
    // recovery row retains its token after the current owner has been cleared.
    internal ActorSqliteAttemptExit? ReadExit(ActorSqliteLease owner)
    {
        ValidateObservation(owner);
        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: true);
        using var command = ForInvocation(connection, transaction, owner.InvocationId);
        BindLease(command, owner);
        command.CommandText = """
            SELECT l.state, r.eligible_at_utc_ticks, e.outcome_kind, e.payload, e.contract, e.report_origin_invocation_id
            FROM actor_attempt_exits AS e
            JOIN actor_invocation_lifecycle AS l USING (application_id, invocation_id)
            LEFT JOIN actor_attempt_recoveries AS r
                ON r.application_id = e.application_id AND r.invocation_id = e.invocation_id
                AND r.attempt_id = e.attempt_id AND r.token_id = $token
            JOIN actor_invocations AS i ON i.application_id = e.application_id AND i.invocation_id = e.invocation_id
            WHERE e.application_id = $app AND e.invocation_id = $invocation AND e.attempt_id = $attempt
                AND (i.source_publication_id IS NOT NULL) = $publicationDelivery
                AND (r.attempt_id IS NOT NULL OR (l.attempt_id = $attempt AND l.token_id = $token))
            """;
        command.Parameters.AddWithValue("$publicationDelivery", publicationDelivery);
        ActorSqliteExitDisposition disposition;
        TargetedCompletion? completion;
        Guid? origin;
        long? eligibleAt;
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read()) return null;
            eligibleAt = reader.IsDBNull(1) ? null : reader.GetInt64(1);
            disposition = eligibleAt.HasValue ? ActorSqliteExitDisposition.Rescheduled : reader.GetString(0) switch
            {
                "completed" => ActorSqliteExitDisposition.Completed,
                "failed_reported_fault" or "failed_lease_expired" => ActorSqliteExitDisposition.Failed,
                "cancelled" => ActorSqliteExitDisposition.Cancelled,
                _ => throw new InvalidOperationException("The retained attempt exit has no committed disposition.")
            };
            completion = reader.GetString(2) == "normal"
                ? new(reader.GetFieldValue<byte[]>(3), reader.GetFieldValue<byte[]>(4)) : null;
            origin = reader.IsDBNull(5) ? null : Guid.Parse(reader.GetString(5));
        }
        var fault = completion is null ? ReadFault(command, origin) : null;
        var work = ReadPinnedWork(connection, transaction, owner.InvocationId);
        transaction.Commit();
        return new(work, disposition, completion, fault, eligibleAt);
    }

    private static NormalizedFaultReport ReadFault(SqliteCommand command, Guid? origin)
    {
        command.CommandText = """
            SELECT ordinal, classification, diagnostic, metadata FROM actor_fault_observations
            WHERE application_id = $app AND invocation_id = $invocation AND attempt_id = $attempt ORDER BY ordinal
            """;
        using var reader = command.ExecuteReader();
        NormalizedFaultObservation? primary = null;
        var cleanup = new List<NormalizedFaultObservation>();
        while (reader.Read())
        {
            var item = new NormalizedFaultObservation(reader.GetString(1), reader.GetFieldValue<byte[]>(2), reader.GetFieldValue<byte[]>(3));
            if (reader.GetInt64(0) == -1) primary = item;
            else cleanup.Add(item);
        }
        return new(primary, cleanup, origin);
    }
}
