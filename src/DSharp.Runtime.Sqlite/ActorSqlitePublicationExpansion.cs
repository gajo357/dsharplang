using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

// The durable progress marker is the invocation's unique publication/subscription
// source key. No registry lookup or actor execution belongs in this transaction.
internal sealed class ActorSqlitePublicationExpansion(
    string path, string applicationId, TimeProvider? clock = null, Action? beforeCommit = null, Action? afterCommit = null)
{
    private readonly TimeProvider clock = clock ?? TimeProvider.System;

    // A discovery snapshot reserves nothing. Another worker can expand any item
    // before the caller tries it. An empty result means no pending pairs.
    internal IReadOnlyList<string> ReadPending(Guid publicationId, int limit)
    {
        ValidatePublicationId(publicationId);
        return ReadPendingPairs(limit, publicationId).Select(pair => pair.SubscriptionId).ToList().AsReadOnly();
    }

    // Each successful pair commits independently. On interruption the next
    // snapshot omits committed pairs and picks up the remaining intents.
    internal IReadOnlyList<Guid> ExpandPending(int limit, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var invocations = new List<Guid>();
        foreach (var (publicationId, subscriptionId) in ReadPendingPairs(limit))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Expand(publicationId, subscriptionId) is { } invocation)
                invocations.Add(invocation);
        }
        return invocations.AsReadOnly();
    }

    private List<(Guid PublicationId, string SubscriptionId)> ReadPendingPairs(int limit, Guid? publicationId = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var command = connection.CreateCommand();
        var publicationFilter = publicationId.HasValue ? "AND d.publication_id = $publication" : "";
        command.CommandText = $"""
            SELECT d.publication_id, d.subscription_id FROM actor_deliveries AS d
            WHERE d.application_id = $app {publicationFilter}
              AND NOT EXISTS (
                SELECT 1 FROM actor_invocations AS i
                WHERE i.application_id = d.application_id AND i.source_publication_id = d.publication_id
                  AND i.source_subscription_id = d.subscription_id)
            ORDER BY d.publication_id, d.subscription_id
            LIMIT $limit
            """;
        command.Parameters.AddWithValue("$app", applicationId);
        if (publicationId is { } id) command.Parameters.AddWithValue("$publication", id.ToString("D"));
        command.Parameters.AddWithValue("$limit", limit);
        using var reader = command.ExecuteReader();
        var pending = new List<(Guid PublicationId, string SubscriptionId)>();
        while (reader.Read()) pending.Add((Guid.ParseExact(reader.GetString(0), "D"), reader.GetString(1)));
        return pending;
    }

    // Null means the pair was never accepted. If acknowledgement is lost after
    // commit, retry the same pair to resolve its original invocation identity.
    internal Guid? Expand(Guid publicationId, string subscriptionId)
    {
        ValidatePublicationId(publicationId);
        CheckedTargetedIdentity.Validate(subscriptionId);

        Guid invocation;
        using (var connection = ActorSqliteDatabase.OpenBound(path, applicationId))
        using (var transaction = connection.BeginTransaction(deferred: false))
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.Parameters.AddWithValue("$app", applicationId);
            command.Parameters.AddWithValue("$publication", publicationId.ToString("D"));
            command.Parameters.AddWithValue("$subscription", subscriptionId);
            if (ReadExpanded(command) is { } existing) return existing;

            invocation = Guid.NewGuid();
            command.Parameters.AddWithValue("$invocation", invocation.ToString("D"));
            command.CommandText = """
                INSERT INTO actor_invocations (application_id, invocation_id, source_publication_id, source_subscription_id,
                    requested_actor_id, selected_actor_id, operation)
                SELECT application_id, $invocation, publication_id, subscription_id,
                    requested_actor_id, selected_actor_id, 'dispatch'
                FROM actor_deliveries
                WHERE application_id = $app AND publication_id = $publication AND subscription_id = $subscription
                """;
            if (command.ExecuteNonQuery() == 0) return null;
            ActorSqlitePublicationRetryStore.CopyToInvocation(command);

            var now = ActorSqliteOwnershipClock.IsEnabled(connection, transaction)
                ? ActorSqliteOwnershipClock.Observe(connection, transaction, clock)
                : clock.GetUtcNow().UtcTicks;
            command.Parameters.Clear();
            command.CommandText = """
                INSERT INTO actor_invocation_lifecycle (application_id, invocation_id, state, eligibility_version,
                    eligible_at_utc_ticks, cancellation_requested)
                VALUES ($app, $invocation, 'eligible', 0, $now, 0)
                """;
            command.Parameters.AddWithValue("$app", applicationId);
            command.Parameters.AddWithValue("$invocation", invocation.ToString("D"));
            command.Parameters.AddWithValue("$now", now);
            if (command.ExecuteNonQuery() != 1)
                throw new InvalidOperationException("SQLite did not write the delivery lifecycle.");
            beforeCommit?.Invoke();
            transaction.Commit();
        }
        afterCommit?.Invoke();
        return invocation;
    }

    private static Guid? ReadExpanded(SqliteCommand command)
    {
        command.CommandText = """
            SELECT i.invocation_id, l.invocation_id
            FROM actor_invocations AS i
            LEFT JOIN actor_invocation_lifecycle AS l USING (application_id, invocation_id)
            WHERE i.application_id = $app AND i.source_publication_id = $publication
              AND i.source_subscription_id = $subscription
            """;
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        if (reader.IsDBNull(1) || !Guid.TryParseExact(reader.GetString(0), "D", out var existing) || existing == Guid.Empty)
            throw new InvalidOperationException("The materialized delivery is missing a valid invocation lifecycle.");
        return existing;
    }

    private static void ValidatePublicationId(Guid publicationId)
    {
        if (publicationId == Guid.Empty)
            throw new ArgumentException("A publication identity is required.", nameof(publicationId));
    }
}
