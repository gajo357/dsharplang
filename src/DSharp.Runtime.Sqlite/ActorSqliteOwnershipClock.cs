using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

// One observation floor per application-bound file. Call only inside the
// provider's immediate transaction so the observation and any transition commit together.
internal static class ActorSqliteOwnershipClock
{
    internal const int SchemaVersion = 5;

    internal static void Create(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"""
            CREATE TABLE actor_ownership_clock (
                singleton INTEGER NOT NULL PRIMARY KEY CHECK (singleton = 1),
                last_utc_ticks INTEGER CHECK (last_utc_ticks IS NULL OR
                    (typeof(last_utc_ticks) = 'integer' AND last_utc_ticks BETWEEN 0 AND 3155378975999999999))
            );
            INSERT INTO actor_ownership_clock (singleton) VALUES (1);
            PRAGMA user_version = {SchemaVersion};
            """;
        command.ExecuteNonQuery();
    }

    internal static void Validate(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'actor_ownership_clock'";
        if (command.ExecuteScalar() is null)
            throw new InvalidOperationException("The ownership clock table is missing.");
        command.CommandText = "SELECT last_utc_ticks FROM actor_ownership_clock WHERE singleton = 1";
        var observation = command.ExecuteScalar();
        if (observation is not DBNull && (observation is not long ticks || ticks < 0 || ticks > DateTimeOffset.MaxValue.UtcTicks))
            throw new InvalidOperationException("The persisted ownership clock is invalid.");
    }

    internal static bool IsEnabled(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version";
        return command.ExecuteScalar() is long version &&
            (version == SchemaVersion || ActorSqliteRetryStore.IsEnabled(version));
    }

    internal static long Observe(SqliteConnection connection, SqliteTransaction transaction, TimeProvider clock)
    {
        var now = clock.GetUtcNow().UtcTicks;
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE actor_ownership_clock SET last_utc_ticks = $now
            WHERE singleton = 1 AND (last_utc_ticks IS NULL OR last_utc_ticks <= $now)
            """;
        command.Parameters.AddWithValue("$now", now);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("The provider UTC clock is earlier than its last committed observation.");
        return now;
    }

    internal static long Deadline(long now, TimeSpan duration)
    {
        if (duration.Ticks > DateTimeOffset.MaxValue.UtcTicks - now)
            throw new ArgumentOutOfRangeException(nameof(duration), "The deadline exceeds the provider UTC clock range.");
        return now + duration.Ticks;
    }
}
