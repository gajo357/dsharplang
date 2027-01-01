using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

// The snapshot belongs to the accepted pair, before there is an invocation.
internal static class ActorSqlitePublicationRetryStore
{
    internal const int SchemaVersion = 7;

    internal static bool IsEnabled(long version) => version == SchemaVersion || ActorSqliteScheduleStore.IsEnabled(version);

    internal static void Validate(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'actor_delivery_retry_policies'";
        if (command.ExecuteScalar() is null)
            throw new InvalidOperationException("The accepted delivery retry policy table is missing.");
    }

    internal static void Write(SqliteConnection connection, SqliteTransaction transaction, PublicationRecord record,
        IReadOnlyDictionary<string, ActorSqliteRetryPolicy> policies)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var initialize = true;
        foreach (var intent in record.Intents)
        {
            if (!policies.TryGetValue(intent.PublicTarget, out var policy)) continue;
            if (initialize)
            {
                Enable(connection, transaction, command);
                initialize = false;
            }
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$app", record.Request.ApplicationId);
            command.Parameters.AddWithValue("$publication", record.PublicationId.ToString("D"));
            command.Parameters.AddWithValue("$subscription", intent.SubscriptionId);
            command.Parameters.AddWithValue("$attempts", policy.MaxAttempts);
            command.Parameters.AddWithValue("$delay", policy.Delay.Ticks);
            command.Parameters.AddWithValue("$effects", policy.RetryEffects);
            if (command.ExecuteNonQuery() != 1)
                throw new InvalidOperationException("The accepted delivery retry policy was not stored.");
        }
    }

    private static void Enable(SqliteConnection connection, SqliteTransaction transaction, SqliteCommand command)
    {
        command.CommandText = "PRAGMA user_version";
        var version = (long)command.ExecuteScalar()!;
        if (!IsEnabled(version)) Create(connection, transaction, version);
        command.CommandText = """
            INSERT INTO actor_delivery_retry_policies (
                application_id, publication_id, subscription_id, max_attempts, delay_ticks, retry_effects)
            VALUES ($app, $publication, $subscription, $attempts, $delay, $effects)
            """;
    }

    // Later bound schema versions retain all of the earlier retry tables.
    internal static void Create(SqliteConnection connection, SqliteTransaction transaction, long version)
    {
        if (version == 4) ActorSqliteOwnershipClock.Create(connection, transaction);
        if (!ActorSqliteRetryStore.IsEnabled(version)) ActorSqliteRetryStore.Create(connection, transaction);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"""
            CREATE TABLE actor_delivery_retry_policies (
                application_id TEXT NOT NULL,
                publication_id TEXT NOT NULL,
                subscription_id TEXT NOT NULL,
                max_attempts INTEGER NOT NULL CHECK (typeof(max_attempts) = 'integer' AND max_attempts BETWEEN 1 AND 2147483647),
                delay_ticks INTEGER NOT NULL CHECK (typeof(delay_ticks) = 'integer' AND delay_ticks BETWEEN 1 AND 3155378975999999999),
                retry_effects INTEGER NOT NULL CHECK (retry_effects IN (0, 1)),
                PRIMARY KEY (application_id, publication_id, subscription_id),
                FOREIGN KEY (application_id, publication_id, subscription_id)
                    REFERENCES actor_deliveries (application_id, publication_id, subscription_id) ON DELETE CASCADE
            );
            PRAGMA user_version = {SchemaVersion};
            """;
        command.ExecuteNonQuery();
    }

    internal static void CopyToInvocation(SqliteCommand command)
    {
        command.CommandText = "PRAGMA user_version";
        if (command.ExecuteScalar() is not long version || !IsEnabled(version)) return;
        command.CommandText = """
            INSERT INTO actor_invocation_retry_policies (application_id, invocation_id, max_attempts, delay_ticks, retry_effects)
            SELECT application_id, $invocation, max_attempts, delay_ticks, retry_effects
            FROM actor_delivery_retry_policies
            WHERE application_id = $app AND publication_id = $publication AND subscription_id = $subscription
            """;
        command.ExecuteNonQuery();
    }
}
