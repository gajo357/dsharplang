using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

internal sealed record ActorSqliteScheduleDefinition(string Name, string Revision, string Expression,
    ScheduleCalendarIdentity Calendar, ScheduleRecoveryPolicy RecoveryPolicy, DateTimeOffset ActivatedAt);

internal sealed record ActorSqliteScheduleState(ActorSqliteScheduleDefinition Definition,
    DateTimeOffset Progress, long DiscardedCount);

// Stores the active calendar and committed progress of a named schedule in a bound file.
internal sealed partial class ActorSqliteScheduleStore(string path, string applicationId, Action? beforeCommit = null,
    Action? afterCommit = null)
{
    internal const int SchemaVersion = 8;

    internal static bool IsEnabled(long version) => version == SchemaVersion || HasOccurrences(version);

    internal ActorSqliteScheduleState Initialize(string name, string revision, string expression,
        string? zoneName, ScheduleRuleSnapshot? snapshot, ScheduleRecoveryPolicy policy,
        DateTimeOffset activation)
    {
        var definition = CheckDefinition(name, revision, expression, zoneName, snapshot, policy, activation, out _);
        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: false);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var version = ReadVersion(command);
        if (IsEnabled(version))
        {
            if (ReadState(command, name) is { } existing)
            {
                if (HasBinding(command, version, existing.Definition))
                    throw new InvalidOperationException("A checked schedule must be initialized through its bound intake.");
                if (!MatchesDefinition(existing.Definition, definition))
                    throw new InvalidOperationException("An initial schedule cannot replace a stored definition.");
                return existing;
            }
            if (HasRevisions(version) && ConflictsWithRetirement(command, definition))
                throw new InvalidOperationException("The initial schedule conflicts with a retired revision or its finalized boundary.");
        }
        else
        {
            if (!ActorSqlitePublicationRetryStore.IsEnabled(version))
                ActorSqlitePublicationRetryStore.Create(connection, transaction, version);
            Create(command);
        }

        WriteInitial(command, definition);
        beforeCommit?.Invoke();
        transaction.Commit();
        return new ActorSqliteScheduleState(definition, activation, 0);
    }

    internal ActorSqliteScheduleState? Read(string name)
    {
        CheckedTargetedIdentity.Validate(name);
        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var command = connection.CreateCommand();
        return IsEnabled(ReadVersion(command)) ? ReadState(command, name) : null;
    }

    internal static void Validate(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT COUNT(*) FROM sqlite_master WHERE
              (type = 'table' AND name = 'actor_schedule_state') OR
              (type = 'trigger' AND name IN ('actor_schedule_application_guard_insert', 'actor_schedule_application_guard_update'))
            """;
        if (command.ExecuteScalar() is not 3L)
            throw new InvalidOperationException("The schedule state table or its application guards are missing.");
        command.CommandText = """
            SELECT COUNT(*) FROM actor_schedule_state AS schedule
            WHERE NOT EXISTS (
                SELECT 1 FROM actor_application_binding
                WHERE singleton = 1 AND application_id = schedule.application_id COLLATE BINARY)
            """;
        if (command.ExecuteScalar() is not 0L)
            throw new InvalidOperationException("Existing schedules belong to another application.");
    }

    private static long ReadVersion(SqliteCommand command)
    {
        command.CommandText = "PRAGMA user_version";
        return (long)command.ExecuteScalar()!;
    }

    private static ActorSqliteScheduleDefinition CheckDefinition(string name, string revision, string expression,
        string? zoneName, ScheduleRuleSnapshot? snapshot, ScheduleRecoveryPolicy policy, DateTimeOffset activation,
        out ScheduleCalendar calendar)
    {
        CheckedTargetedIdentity.Validate(name);
        CheckedTargetedIdentity.Validate(revision);
        ArgumentNullException.ThrowIfNull(policy);
        if (activation.Offset != TimeSpan.Zero)
            throw new ArgumentException("Schedule activation must be in UTC.", nameof(activation));
        if (!NumericCronSchedule.TryParse(expression, out var cron))
            throw new ArgumentException("A checked numeric cron expression is required.", nameof(expression));
        if (!ScheduleCalendar.TryBind(cron, zoneName, snapshot, null, out var checkedCalendar))
            throw new ArgumentException("The schedule timezone must resolve through the supplied rules.", nameof(zoneName));
        calendar = checkedCalendar;
        return new(name, revision, expression, calendar.Identity, policy, activation);
    }

    private static void Create(SqliteCommand command)
    {
        command.CommandText = $"""
            CREATE TABLE actor_schedule_state (
                application_id TEXT NOT NULL CHECK (length(application_id) > 0),
                name TEXT NOT NULL CHECK (length(name) > 0),
                revision TEXT NOT NULL CHECK (length(revision) > 0),
                expression TEXT NOT NULL CHECK (length(expression) > 0),
                canonical_zone TEXT NOT NULL CHECK (length(canonical_zone) > 0),
                rule_release TEXT,
                rule_fingerprint TEXT,
                missed_policy TEXT NOT NULL,
                maximum_count INTEGER NOT NULL,
                maximum_age_ticks INTEGER NOT NULL,
                activated_utc_ticks INTEGER NOT NULL CHECK (activated_utc_ticks BETWEEN 0 AND 3155378975999999999),
                progress_utc_ticks INTEGER NOT NULL CHECK (progress_utc_ticks BETWEEN activated_utc_ticks AND 3155378975999999999),
                discarded_count INTEGER NOT NULL CHECK (discarded_count >= 0),
                PRIMARY KEY (application_id, name),
                CHECK ((rule_release IS NULL AND rule_fingerprint IS NULL AND canonical_zone = 'UTC') OR
                    (rule_release IS NOT NULL AND length(rule_release) > 0 AND
                     rule_fingerprint IS NOT NULL AND length(rule_fingerprint) = 64)),
                CHECK ((missed_policy = 'skip' AND maximum_count = 0 AND maximum_age_ticks = 0) OR
                    (missed_policy = 'run-once' AND maximum_count = 1 AND maximum_age_ticks = {TimeSpan.MaxValue.Ticks}) OR
                    (missed_policy = 'catch-up' AND maximum_count BETWEEN 1 AND 2147483647 AND maximum_age_ticks > 0))
            ) STRICT;
            CREATE TRIGGER actor_schedule_application_guard_insert BEFORE INSERT ON actor_schedule_state
            WHEN NOT EXISTS (SELECT 1 FROM actor_application_binding
                WHERE singleton = 1 AND application_id = NEW.application_id COLLATE BINARY)
            BEGIN SELECT RAISE(ABORT, 'application binding mismatch'); END;
            CREATE TRIGGER actor_schedule_application_guard_update BEFORE UPDATE ON actor_schedule_state
            WHEN NOT EXISTS (SELECT 1 FROM actor_application_binding
                WHERE singleton = 1 AND application_id = NEW.application_id COLLATE BINARY)
            BEGIN SELECT RAISE(ABORT, 'application binding mismatch'); END;
            PRAGMA user_version = {SchemaVersion};
            """;
        command.ExecuteNonQuery();
    }

    private ActorSqliteScheduleState? ReadState(SqliteCommand command, string name)
    {
        command.CommandText = """
            SELECT revision, expression, canonical_zone, rule_release, rule_fingerprint,
                   missed_policy, maximum_count, maximum_age_ticks, activated_utc_ticks,
                   progress_utc_ticks, discarded_count
            FROM actor_schedule_state WHERE application_id = $app AND name = $name
            """;
        command.Parameters.Clear();
        command.Parameters.AddWithValue("$app", applicationId);
        command.Parameters.AddWithValue("$name", name);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;

        ScheduleRuleArtifact? artifact = reader.IsDBNull(3) ? null : new(reader.GetString(3), reader.GetString(4));
        var policy = reader.GetString(5) switch
        {
            "skip" => ScheduleRecoveryPolicy.Skip,
            "run-once" => ScheduleRecoveryPolicy.RunOnce,
            "catch-up" => ScheduleRecoveryPolicy.CatchUp(reader.GetInt32(6), TimeSpan.FromTicks(reader.GetInt64(7))),
            _ => throw new InvalidOperationException("The stored schedule recovery policy is invalid.")
        };
        var definition = new ActorSqliteScheduleDefinition(name, reader.GetString(0), reader.GetString(1),
            new(reader.GetString(2), artifact), policy, new(reader.GetInt64(8), TimeSpan.Zero));
        return new(definition, new(reader.GetInt64(9), TimeSpan.Zero), reader.GetInt64(10));
    }

    private void WriteInitial(SqliteCommand command, ActorSqliteScheduleDefinition definition)
    {
        command.CommandText = """
            INSERT INTO actor_schedule_state (application_id, name, revision, expression, canonical_zone,
                rule_release, rule_fingerprint, missed_policy, maximum_count, maximum_age_ticks,
                activated_utc_ticks, progress_utc_ticks, discarded_count)
            VALUES ($app, $name, $revision, $expression, $zone, $release, $fingerprint, $policy, $count, $age,
                $activation, $activation, 0)
            """;
        BindDefinition(command, definition);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("SQLite did not write the initial schedule state.");
    }

    private void BindDefinition(SqliteCommand command, ActorSqliteScheduleDefinition definition)
    {
        BindSchedule(command, definition);
        command.Parameters.AddWithValue("$expression", definition.Expression);
        command.Parameters.AddWithValue("$zone", definition.Calendar.CanonicalZone);
        command.Parameters.AddWithValue("$release", (object?)definition.Calendar.Artifact?.SourceRelease ?? DBNull.Value);
        command.Parameters.AddWithValue("$fingerprint", (object?)definition.Calendar.Artifact?.Fingerprint ?? DBNull.Value);
        command.Parameters.AddWithValue("$policy", PolicyName(definition.RecoveryPolicy));
        command.Parameters.AddWithValue("$count", definition.RecoveryPolicy.RetainedCount);
        command.Parameters.AddWithValue("$age", definition.RecoveryPolicy.MaximumAge.Ticks);
        command.Parameters.AddWithValue("$activation", definition.ActivatedAt.UtcTicks);
    }

    private static bool MatchesDefinition(ActorSqliteScheduleDefinition stored, ActorSqliteScheduleDefinition supplied) =>
        stored with { RecoveryPolicy = supplied.RecoveryPolicy } == supplied &&
        PolicyName(stored.RecoveryPolicy) == PolicyName(supplied.RecoveryPolicy) &&
        stored.RecoveryPolicy.RetainedCount == supplied.RecoveryPolicy.RetainedCount &&
        stored.RecoveryPolicy.MaximumAge == supplied.RecoveryPolicy.MaximumAge;

    private static string PolicyName(ScheduleRecoveryPolicy policy)
    {
        if (policy == ScheduleRecoveryPolicy.Skip) return "skip";
        if (policy == ScheduleRecoveryPolicy.RunOnce) return "run-once";
        return "catch-up";
    }
}
