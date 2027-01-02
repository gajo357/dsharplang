using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

internal sealed class ActorSqliteScheduleRecovery(string applicationId, string path,
    ActorSqliteScheduleState initial, DateTimeOffset cutoff, ScheduleRecoveryScan scan)
{
    internal string ApplicationId { get; } = applicationId;
    internal string Path { get; } = path;
    internal ActorSqliteScheduleState Initial { get; } = initial;
    internal DateTimeOffset Cutoff { get; } = cutoff;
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
    internal static bool HasOccurrences(long version) => version == OccurrenceSchemaVersion || HasRevisions(version);

    internal ActorSqliteScheduleRecovery BeginRecovery(string name, ScheduleRuleSnapshot? snapshot,
        DateTimeOffset cutoff)
    {
        var initial = Read(name) ?? throw new InvalidOperationException("The schedule is not initialized.");
        var definition = initial.Definition;
        string? zoneName = definition.Calendar.Artifact is null ? null : definition.Calendar.CanonicalZone;
        if (!NumericCronSchedule.TryParse(definition.Expression, out var cron) ||
            !ScheduleCalendar.TryBind(cron, zoneName, snapshot, definition.Calendar, out var calendar))
            throw new InvalidOperationException("The stored schedule requires its original calendar rules.");
        return CreateRecoveryScan(initial, calendar, cutoff);
    }

    private ActorSqliteScheduleRecovery CreateRecoveryScan(ActorSqliteScheduleState initial,
        ScheduleCalendar calendar, DateTimeOffset cutoff) =>
        new(applicationId, path, initial, cutoff, new(calendar, initial.Definition.RecoveryPolicy, initial.Progress, cutoff));

    // The route and payload come from the embedding's checked binding. The
    // occurrence key is independent of the ordinary queue's submission identity.
    // False requires rereading committed progress and discarding the old scan.
    internal bool CommitRecovery<TMessage, TResult>(ActorSqliteScheduleRecovery recovery,
        TargetedIntakeRoute<TMessage, TResult> route, TMessage message, ActorSqliteRetryPolicy? retryPolicy = null,
        CancellationToken cancellationToken = default)
    {
        var selection = RequireCompletedSelection(recovery);
        cancellationToken.ThrowIfCancellationRequested();

        var initial = recovery.Initial;
        var discardedTotal = checked(initial.DiscardedCount + selection.DiscardedCount);
        var binding = EncodeOccurrences(selection, route, message, retryPolicy);

        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: false);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var version = ReadVersion(command);
        if (!IsEnabled(version) || !MatchesState(command, initial) || HasBinding(command, version, initial.Definition))
            return false;
        cancellationToken.ThrowIfCancellationRequested();

        if (selection.Progress == initial.Progress) return true;
        if (version == SchemaVersion) CreateOccurrences(command);
        WriteOccurrences(command, initial.Definition, selection.Occurrences, binding, cancellationToken);
        AdvanceProgress(command, initial, selection.Progress.UtcTicks, discardedTotal);
        CommitScheduleTransaction(transaction, cancellationToken);
        return true;
    }

    private ScheduleRecoverySelection RequireCompletedSelection(ActorSqliteScheduleRecovery recovery)
    {
        ArgumentNullException.ThrowIfNull(recovery);
        if (recovery.ApplicationId != applicationId || recovery.Path != path)
            throw new ArgumentException("The recovery belongs to a different store.", nameof(recovery));
        return recovery.Selection ?? throw new InvalidOperationException("The recovery scan has not completed.");
    }

    private bool MatchesState(SqliteCommand command, ActorSqliteScheduleState initial) =>
        ReadState(command, initial.Definition.Name) is { } stored &&
        MatchesDefinition(stored.Definition, initial.Definition) && stored.Progress == initial.Progress &&
        stored.DiscardedCount == initial.DiscardedCount;

    private static QueueBinding EncodeOccurrences<TMessage, TResult>(ScheduleRecoverySelection selection,
        TargetedIntakeRoute<TMessage, TResult> route, TMessage message, ActorSqliteRetryPolicy? retryPolicy)
    {
        ArgumentNullException.ThrowIfNull(route);
        byte[] payload = [];
        if (selection.Occurrences.Count != 0)
        {
            payload = route.Input.Encode(message);
            retryPolicy?.Validate(selection.Progress.UtcTicks);
        }
        return new(route.TargetId, route.ImplementationId, route.ContractMetadata.ToArray(), payload, retryPolicy);
    }

    private void WriteOccurrences(SqliteCommand command, ActorSqliteScheduleDefinition definition,
        IReadOnlyList<DateTimeOffset> occurrences, QueueBinding binding, CancellationToken cancellationToken)
    {
        foreach (var instant in occurrences)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var invocation = Guid.NewGuid().ToString("D");
            var request = new TargetedRequest(applicationId, Guid.NewGuid().ToString("D"), TargetedOperation.Dispatch,
                binding.Target, binding.Payload, binding.Contract, []);
            ActorSqliteTargetedIntake.WriteAcceptance(command.Connection!, command.Transaction!, request, binding.Implementation,
                invocation, instant.UtcTicks, binding.Retry);
            WriteOccurrence(command, definition, instant.UtcTicks, invocation);
        }
    }

    private void CommitScheduleTransaction(SqliteTransaction transaction, CancellationToken cancellationToken)
    {
        beforeCommit?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        transaction.Commit();
        afterCommit?.Invoke();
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
