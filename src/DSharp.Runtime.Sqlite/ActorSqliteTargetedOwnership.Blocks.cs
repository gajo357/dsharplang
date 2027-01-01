namespace DSharp.Runtime.Sqlite;

internal sealed record ActorSqliteExecutionBlock(ActorSqlitePinnedWork Work, string Id, BlockReason Reason);

internal sealed partial class ActorSqliteTargetedOwnership
{
    internal ActorSqliteExecutionBlock? Block(ActorSqliteClaim claim, BlockReason reason)
    {
        var owner = claim.Lease;
        ValidateObservation(owner);
        var storedReason = reason switch
        {
            BlockReason.ImplementationUnavailable => "implementation_unavailable",
            BlockReason.Incompatible => "incompatible",
            _ => throw new ArgumentOutOfRangeException(nameof(reason))
        };

        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: false);
        var current = ReadRunning(connection, transaction, owner.InvocationId);
        if (current is null || current.Value.Cancelled || current.Value.Lease.AttemptId != owner.AttemptId ||
            current.Value.Lease.Token != owner.Token) return null;
        var now = ActorSqliteOwnershipClock.Observe(connection, transaction, clock);
        if (now >= current.Value.Lease.UntilUtcTicks)
        {
            transaction.Commit();
            return null;
        }

        var id = Guid.NewGuid().ToString("D");
        using var command = ForInvocation(connection, transaction, owner.InvocationId);
        command.CommandText = """
            UPDATE actor_invocation_lifecycle SET state = 'blocked', block_id = $block, block_reason = $reason
            WHERE application_id = $app AND invocation_id = $invocation
            """;
        command.Parameters.AddWithValue("$block", id);
        command.Parameters.AddWithValue("$reason", storedReason);
        RequireChanges(command, 1);
        transaction.Commit();
        return new(claim.Work, id, reason);
    }

    internal ActorSqliteExecutionBlock? ReadBlock(string invocationId)
    {
        CheckedTargetedIdentity.Validate(invocationId);
        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: true);
        using var command = ForInvocation(connection, transaction, invocationId);
        command.CommandText = """
            SELECT l.block_id, l.block_reason FROM actor_invocation_lifecycle AS l
            JOIN actor_invocations AS i USING (application_id, invocation_id)
            WHERE l.application_id = $app AND l.invocation_id = $invocation
                AND l.state = 'blocked' AND (i.source_publication_id IS NOT NULL) = $publicationDelivery
            """;
        command.Parameters.AddWithValue("$publicationDelivery", publicationDelivery);
        string id;
        BlockReason reason;
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read()) return null;
            id = reader.GetString(0);
            reason = reader.GetString(1) switch
            {
                "implementation_unavailable" => BlockReason.ImplementationUnavailable,
                "incompatible" => BlockReason.Incompatible,
                _ => throw new InvalidOperationException("The retained execution block has no recognized reason.")
            };
        }
        var work = ReadPinnedWork(connection, transaction, invocationId);
        transaction.Commit();
        return new(work, id, reason);
    }

    internal bool ReleaseBlock(ActorSqliteExecutionBlock observed) => Transact((connection, transaction, now) =>
    {
        using var command = ForInvocation(connection, transaction, observed.Work.InvocationId);
        command.CommandText = """
            UPDATE actor_invocation_lifecycle SET state = 'eligible', eligibility_version = eligibility_version + 1,
                eligible_at_utc_ticks = $now, attempt_id = NULL, token_id = NULL, lease_until_utc_ticks = NULL,
                block_id = NULL, block_reason = NULL
            WHERE application_id = $app AND invocation_id = $invocation
                AND state = 'blocked' AND block_id = $block AND cancellation_requested = 0
                AND EXISTS (
                    SELECT 1 FROM actor_invocations AS i
                    WHERE i.application_id = $app AND i.invocation_id = $invocation
                        AND (i.source_publication_id IS NOT NULL) = $publicationDelivery
                )
            """;
        command.Parameters.AddWithValue("$now", now);
        command.Parameters.AddWithValue("$block", observed.Id);
        command.Parameters.AddWithValue("$publicationDelivery", publicationDelivery);
        return command.ExecuteNonQuery() == 1;
    });
}
