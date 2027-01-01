using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

internal enum ActorSqliteRetryDelayKind { Fixed }

// The embedding supplies these target-wide settings before the host starts.
internal sealed record ActorSqliteRetryPolicy(int MaxAttempts, TimeSpan Delay, bool RetryEffects,
    ActorSqliteRetryDelayKind DelayKind = ActorSqliteRetryDelayKind.Fixed)
{
    internal void Validate(long now)
    {
        if (MaxAttempts <= 0) throw new ArgumentOutOfRangeException(nameof(MaxAttempts));
        if (Delay <= TimeSpan.Zero || Delay.Ticks > DateTimeOffset.MaxValue.UtcTicks - now)
            throw new ArgumentOutOfRangeException(nameof(Delay));
        if (DelayKind != ActorSqliteRetryDelayKind.Fixed)
            throw new ArgumentOutOfRangeException(nameof(DelayKind));
    }
}

internal static class ActorSqliteRetryStore
{
    internal const int SchemaVersion = 6;

    internal static bool IsEnabled(long version) => version == SchemaVersion || ActorSqlitePublicationRetryStore.IsEnabled(version);

    internal static void Create(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"""
            CREATE TABLE actor_invocation_retry_policies (
                application_id TEXT NOT NULL,
                invocation_id TEXT NOT NULL,
                max_attempts INTEGER NOT NULL CHECK (typeof(max_attempts) = 'integer' AND max_attempts BETWEEN 1 AND 2147483647),
                delay_ticks INTEGER NOT NULL CHECK (typeof(delay_ticks) = 'integer' AND delay_ticks BETWEEN 1 AND 3155378975999999999),
                retry_effects INTEGER NOT NULL CHECK (retry_effects IN (0, 1)),
                PRIMARY KEY (application_id, invocation_id),
                FOREIGN KEY (application_id, invocation_id) REFERENCES actor_invocations (application_id, invocation_id) ON DELETE CASCADE
            );
            PRAGMA user_version = {SchemaVersion};
            """;
        command.ExecuteNonQuery();
    }

    internal static void Validate(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'actor_invocation_retry_policies'";
        if (command.ExecuteScalar() is null) throw new InvalidOperationException("The accepted retry policy table is missing.");
    }

    internal static void Write(SqliteCommand command, ActorSqliteRetryPolicy policy)
    {
        command.CommandText = """
            INSERT INTO actor_invocation_retry_policies (application_id, invocation_id, max_attempts, delay_ticks, retry_effects)
            VALUES ($app, $invocation, $attempts, $delay, $effects)
            """;
        command.Parameters.AddWithValue("$attempts", policy.MaxAttempts);
        command.Parameters.AddWithValue("$delay", policy.Delay.Ticks);
        command.Parameters.AddWithValue("$effects", policy.RetryEffects);
        if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("The accepted retry policy was not stored.");
    }

    internal static ActorSqliteRetryPolicy? Read(SqliteCommand command)
    {
        command.CommandText = "PRAGMA user_version";
        if (command.ExecuteScalar() is not long version || !IsEnabled(version)) return null;
        command.CommandText = """
            SELECT max_attempts, delay_ticks, retry_effects FROM actor_invocation_retry_policies
            WHERE application_id = $app AND invocation_id = $invocation
            """;
        using var reader = command.ExecuteReader();
        return reader.Read() ? new(reader.GetInt32(0), TimeSpan.FromTicks(reader.GetInt64(1)), reader.GetBoolean(2)) : null;
    }

    internal static long? NextEligibility(SqliteCommand command, ActorSqliteRetryPolicy policy, long now)
    {
        if (!policy.RetryEffects || policy.Delay.Ticks > DateTimeOffset.MaxValue.UtcTicks - now) return null;
        command.CommandText = "SELECT COUNT(*) FROM actor_attempts WHERE application_id = $app AND invocation_id = $invocation";
        return (long)command.ExecuteScalar()! < policy.MaxAttempts ? ActorSqliteOwnershipClock.Deadline(now, policy.Delay) : null;
    }
}
