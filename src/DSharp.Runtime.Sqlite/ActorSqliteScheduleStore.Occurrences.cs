using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

internal sealed class ActorSqliteScheduleRecovery(string applicationId, string path,
    ActorSqliteScheduleState initial, ScheduleRecoveryScan scan)
{
    internal string ApplicationId { get; } = applicationId;
    internal string Path { get; } = path;
    internal ActorSqliteScheduleState Initial { get; } = initial;
    internal ScheduleRecoverySelection? Selection { get; private set; }

    // A cancelled or incomplete scan cannot supply a batch to the store.
    internal bool Advance(int stepBudget, CancellationToken cancellationToken = default)
    {
        Selection = scan.Advance(stepBudget, cancellationToken);
        return Selection is not null;
    }
}

internal sealed partial class ActorSqliteScheduleStore
{
    internal const int OccurrenceSchemaVersion = 9;

    internal ActorSqliteScheduleRecovery BeginRecovery(string name, ScheduleRuleSnapshot? snapshot,
        DateTimeOffset cutoff)
    {
        var initial = Read(name) ?? throw new InvalidOperationException("The schedule is not initialized.");
        var definition = initial.Definition;
        string? zoneName = definition.Calendar.Artifact is null ? null : definition.Calendar.CanonicalZone;
        if (!NumericCronSchedule.TryParse(definition.Expression, out var cron) ||
            !ScheduleCalendar.TryBind(cron, zoneName, snapshot, definition.Calendar, out var calendar))
            throw new InvalidOperationException("The stored schedule requires its original calendar rules.");
        return new(applicationId, path, initial, new(calendar, definition.RecoveryPolicy, initial.Progress, cutoff));
    }

    // The route and payload come from the embedding's checked binding. The
    // occurrence key is independent of the ordinary queue's submission identity.
    // False requires rereading committed progress and discarding the old scan.
    internal bool CommitRecovery<TMessage, TResult>(ActorSqliteScheduleRecovery recovery,
        TargetedIntakeRoute<TMessage, TResult> route, TMessage message, ActorSqliteRetryPolicy? retryPolicy = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recovery);
        ArgumentNullException.ThrowIfNull(route);
        if (recovery.ApplicationId != applicationId || recovery.Path != path)
            throw new ArgumentException("The recovery belongs to a different store.", nameof(recovery));
        var selection = recovery.Selection ?? throw new InvalidOperationException("The recovery scan has not completed.");
        cancellationToken.ThrowIfCancellationRequested();

        var initial = recovery.Initial;
        var definition = initial.Definition;
        var discardedTotal = checked(initial.DiscardedCount + selection.DiscardedCount);
        var payload = selection.Occurrences.Count == 0 ? [] : route.Input.Encode(message);
        var contract = route.ContractMetadata.ToArray();
        if (selection.Occurrences.Count != 0)
            retryPolicy?.Validate(selection.Progress.UtcTicks);

        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: false);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var version = ReadVersion(command);
        if (!IsEnabled(version) || ReadState(command, definition.Name) is not { } stored ||
            !MatchesDefinition(stored.Definition, definition) || stored.Progress != initial.Progress ||
            stored.DiscardedCount != initial.DiscardedCount)
            return false;
        cancellationToken.ThrowIfCancellationRequested();

        if (selection.Progress == initial.Progress) return true;
        if (version == SchemaVersion) CreateOccurrences(command);
        foreach (var instant in selection.Occurrences)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var invocation = Guid.NewGuid().ToString("D");
            var request = new TargetedRequest(applicationId, Guid.NewGuid().ToString("D"), TargetedOperation.Dispatch,
                route.TargetId, payload, contract, []);
            ActorSqliteTargetedIntake.WriteAcceptance(connection, transaction, request, route.ImplementationId,
                invocation, instant.UtcTicks, retryPolicy);
            WriteOccurrence(command, definition, instant.UtcTicks, invocation);
        }

        AdvanceProgress(command, initial, selection.Progress.UtcTicks, discardedTotal);
        beforeCommit?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        transaction.Commit();
        afterCommit?.Invoke();
        return true;
    }

    private static void CreateOccurrences(SqliteCommand command)
    {
        command.CommandText = $"""
            CREATE TABLE actor_schedule_occurrences (
                application_id TEXT NOT NULL CHECK (length(application_id) > 0),
                name TEXT NOT NULL CHECK (length(name) > 0),
                revision TEXT NOT NULL CHECK (length(revision) > 0),
                scheduled_utc_ticks INTEGER NOT NULL CHECK (scheduled_utc_ticks BETWEEN 0 AND 3155378975999999999),
                invocation_id TEXT NOT NULL,
                PRIMARY KEY (application_id, name, revision, scheduled_utc_ticks),
                UNIQUE (application_id, invocation_id),
                FOREIGN KEY (application_id, invocation_id) REFERENCES actor_invocations (application_id, invocation_id)
            ) STRICT;
            PRAGMA user_version = {OccurrenceSchemaVersion};
            """;
        command.Parameters.Clear();
        command.ExecuteNonQuery();
    }

    internal static void ValidateOccurrences(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'actor_schedule_occurrences'";
        if (command.ExecuteScalar() is null)
            throw new InvalidOperationException("The schedule occurrence table is missing.");
    }

    private void WriteOccurrence(SqliteCommand command, ActorSqliteScheduleDefinition definition, long ticks,
        string invocation)
    {
        command.CommandText = """
            INSERT INTO actor_schedule_occurrences (application_id, name, revision, scheduled_utc_ticks, invocation_id)
            VALUES ($app, $name, $revision, $ticks, $invocation)
            """;
        BindSchedule(command, definition);
        command.Parameters.AddWithValue("$ticks", ticks);
        command.Parameters.AddWithValue("$invocation", invocation);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("SQLite did not write the schedule occurrence.");
    }

    private void AdvanceProgress(SqliteCommand command, ActorSqliteScheduleState initial, long progress,
        long discardedTotal)
    {
        command.CommandText = """
            UPDATE actor_schedule_state SET progress_utc_ticks = $progress, discarded_count = $discards
            WHERE application_id = $app AND name = $name AND revision = $revision
              AND progress_utc_ticks = $initial_progress AND discarded_count = $initial_discards
            """;
        BindSchedule(command, initial.Definition);
        command.Parameters.AddWithValue("$progress", progress);
        command.Parameters.AddWithValue("$discards", discardedTotal);
        command.Parameters.AddWithValue("$initial_progress", initial.Progress.UtcTicks);
        command.Parameters.AddWithValue("$initial_discards", initial.DiscardedCount);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("SQLite did not advance the schedule progress.");
    }

    private void BindSchedule(SqliteCommand command, ActorSqliteScheduleDefinition definition)
    {
        command.Parameters.Clear();
        command.Parameters.AddWithValue("$app", applicationId);
        command.Parameters.AddWithValue("$name", definition.Name);
        command.Parameters.AddWithValue("$revision", definition.Revision);
    }
}
