using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

internal sealed partial class ActorSqliteScheduleStore
{
    internal const int BindingSchemaVersion = 11;

    private sealed record QueueBinding(string Target, string Implementation, byte[] Contract, byte[] Payload,
        ActorSqliteRetryPolicy? Retry);

    internal sealed class BoundRecovery
    {
        private readonly ActorSqliteScheduleStore store;
        private readonly ActorSqliteScheduleRecovery scan;
        private readonly QueueBinding binding;

        internal BoundRecovery(ActorSqliteScheduleStore store, FrozenHostSchedule schedule,
            ActorSqliteRetryPolicy? retry, DateTimeOffset cutoff, CancellationToken cancellationToken = default)
        {
            this.store = store;
            var (initial, storedBinding) = store.ReadBoundSnapshot(schedule, retry, cancellationToken);
            binding = storedBinding;
            scan = store.CreateRecoveryScan(initial, schedule.Calendar, cutoff);
        }

        internal bool Advance(int stepBudget, CancellationToken cancellationToken = default) =>
            scan.Advance(stepBudget, cancellationToken);

        internal bool Commit(CancellationToken cancellationToken = default) =>
            store.CommitBoundRecovery(scan, binding, cancellationToken);

        internal bool Activate(ActorSqliteScheduleStore destination, FrozenHostSchedule replacement,
            ActorSqliteRetryPolicy? retry, CancellationToken cancellationToken) =>
            destination.ActivateBoundRevision(scan, binding, replacement, retry, cancellationToken);
    }

    internal sealed class BoundLive
    {
        private readonly ActorSqliteScheduleStore store;
        private readonly ActorSqliteScheduleState initial;
        private readonly QueueBinding binding;
        private readonly ScheduleLiveScan scan;
        private ScheduleLiveSelection? selection;

        internal BoundLive(ActorSqliteScheduleStore store, FrozenHostSchedule schedule,
            ActorSqliteRetryPolicy? retry, DateTimeOffset cutoff, int batchLimit,
            CancellationToken cancellationToken = default)
        {
            this.store = store;
            (initial, binding) = store.ReadBoundSnapshot(schedule, retry, cancellationToken);
            scan = new ScheduleLiveScan(schedule.Calendar, initial.Progress, cutoff, batchLimit);
        }

        internal bool Advance(int stepBudget, CancellationToken cancellationToken = default)
        {
            selection = scan.Advance(stepBudget, cancellationToken);
            return selection is not null;
        }

        internal DateTimeOffset Progress =>
            (selection ?? throw new InvalidOperationException("The live scan has not completed.")).Progress;

        internal bool Commit(CancellationToken cancellationToken = default)
        {
            var completed = selection ?? throw new InvalidOperationException("The live scan has not completed.");
            return store.CommitBoundOccurrences(initial, binding, completed.Progress, completed.Occurrences,
                0, cancellationToken);
        }
    }

    internal ActorSqliteScheduleState InitializeBound(FrozenHostSchedule schedule, ActorSqliteRetryPolicy? retry,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (definition, binding) = BindingInputs(schedule, retry);
        retry?.Validate(schedule.ActivatedAt.UtcTicks);

        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: false);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var version = ReadVersion(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsEnabled(version) && ReadState(command, schedule.Name) is { } existing)
        {
            RequireMatchingBinding(command, version, existing.Definition, definition, binding, schedule);
            return existing;
        }
        if (HasRevisions(version) && ConflictsWithRetirement(command, definition))
            throw Incompatible(schedule, "retired revision or finalized boundary");

        if (!IsEnabled(version))
        {
            if (!ActorSqlitePublicationRetryStore.IsEnabled(version))
                ActorSqlitePublicationRetryStore.Create(connection, transaction, version);
            Create(command);
            version = SchemaVersion;
        }
        EnsureRevisionSchema(command, version);
        if (version != BindingSchemaVersion) CreateBindings(command);
        WriteInitial(command, definition);
        WriteBinding(command, definition, binding);
        CommitScheduleTransaction(transaction, cancellationToken);
        return new(definition, definition.ActivatedAt, 0);
    }

    private (ActorSqliteScheduleState Initial, QueueBinding Binding) ReadBoundSnapshot(FrozenHostSchedule schedule,
        ActorSqliteRetryPolicy? retry, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (definition, binding) = BindingInputs(schedule, retry);
        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: true);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var version = ReadVersion(command);
        if (!IsEnabled(version) || ReadState(command, schedule.Name) is not { } initial)
            throw Incompatible(schedule, "missing stored definition");
        var stored = RequireMatchingBinding(command, version, initial.Definition, definition, binding, schedule);
        cancellationToken.ThrowIfCancellationRequested();
        return (initial, stored);
    }

    private bool CommitBoundRecovery(ActorSqliteScheduleRecovery recovery, QueueBinding expected,
        CancellationToken cancellationToken)
    {
        var selection = RequireCompletedSelection(recovery);
        return CommitBoundOccurrences(recovery.Initial, expected, selection.Progress, selection.Occurrences,
            selection.DiscardedCount, cancellationToken);
    }

    private bool CommitBoundOccurrences(ActorSqliteScheduleState initial, QueueBinding expected,
        DateTimeOffset progress, IReadOnlyList<DateTimeOffset> occurrences, long discardedCount,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: false);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        if (ReadMatchingBinding(command, initial, expected) is not { } current)
            return false;
        cancellationToken.ThrowIfCancellationRequested();
        if (progress == initial.Progress) return true;

        var discardedTotal = checked(initial.DiscardedCount + discardedCount);
        if (occurrences.Count != 0) current.Retry?.Validate(progress.UtcTicks);
        WriteOccurrences(command, initial.Definition, occurrences, current, cancellationToken);
        AdvanceProgress(command, initial, progress.UtcTicks, discardedTotal);
        CommitScheduleTransaction(transaction, cancellationToken);
        return true;
    }

    private QueueBinding? ReadMatchingBinding(SqliteCommand command, ActorSqliteScheduleState initial, QueueBinding expected) =>
        ReadVersion(command) == BindingSchemaVersion && MatchesState(command, initial)
            ? ReadExactBinding(command, initial.Definition, expected) : null;

    private QueueBinding? ReadExactBinding(SqliteCommand command, ActorSqliteScheduleDefinition definition, QueueBinding expected) =>
        ReadBinding(command, definition) is { } current &&
        ChangedQueueField(current, expected) is null ? current : null;

    private (ActorSqliteScheduleDefinition Definition, QueueBinding Binding) BindingInputs(
        FrozenHostSchedule schedule, ActorSqliteRetryPolicy? retry)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        if (schedule.ApplicationId != applicationId)
            throw Incompatible(schedule, "application");
        return (new(schedule.Name, schedule.Revision, schedule.Descriptor.Expression, schedule.Calendar.Identity,
                schedule.RecoveryPolicy, schedule.ActivatedAt),
            new(schedule.PublicTargetId, schedule.ImplementationId, schedule.Message.Identity, schedule.Message.Payload, retry));
    }

    private QueueBinding RequireMatchingBinding(SqliteCommand command, long version, ActorSqliteScheduleDefinition existing,
        ActorSqliteScheduleDefinition definition, QueueBinding binding, FrozenHostSchedule schedule)
    {
        if (ChangedDefinitionField(existing, definition) is { } field)
            throw Incompatible(schedule, field);
        if (version != BindingSchemaVersion || ReadBinding(command, definition) is not { } stored)
            throw Incompatible(schedule, "missing stored queue binding");
        if (ChangedQueueField(stored, binding) is { } queueField)
            throw Incompatible(schedule, queueField);
        return stored;
    }

    private static string? ChangedDefinitionField(ActorSqliteScheduleDefinition stored, ActorSqliteScheduleDefinition supplied)
    {
        if (stored.Revision != supplied.Revision) return "revision";
        if (stored.Expression != supplied.Expression) return "cron expression";
        if (stored.Calendar != supplied.Calendar) return "calendar rules";
        if (stored.ActivatedAt != supplied.ActivatedAt) return "activation";
        return MatchesDefinition(stored, supplied) ? null : "recovery policy";
    }

    private static string? ChangedQueueField(QueueBinding stored, QueueBinding supplied)
    {
        if (stored.Target != supplied.Target) return "target";
        if (stored.Implementation != supplied.Implementation) return "implementation";
        if (!stored.Contract.AsSpan().SequenceEqual(supplied.Contract)) return "contract";
        if (!stored.Payload.AsSpan().SequenceEqual(supplied.Payload)) return "payload";
        return stored.Retry == supplied.Retry ? null : "retry policy";
    }

    private static InvalidOperationException Incompatible(FrozenHostSchedule schedule, string field) =>
        new($"Schedule '{schedule.Name}' revision '{schedule.Revision}' is incompatible: {field}.");

    private static void CreateBindings(SqliteCommand command)
    {
        command.CommandText = $"""
            CREATE TABLE actor_schedule_bindings (
                application_id TEXT NOT NULL,
                name TEXT NOT NULL,
                revision TEXT NOT NULL CHECK (length(revision) > 0),
                target_id TEXT NOT NULL CHECK (length(target_id) > 0),
                implementation_id TEXT NOT NULL CHECK (length(implementation_id) > 0),
                contract BLOB NOT NULL CHECK (length(contract) > 0),
                payload BLOB NOT NULL,
                max_attempts INTEGER,
                delay_ticks INTEGER,
                retry_effects INTEGER,
                PRIMARY KEY (application_id, name),
                FOREIGN KEY (application_id, name)
                    REFERENCES actor_schedule_state (application_id, name) ON DELETE CASCADE,
                CHECK ((max_attempts IS NULL AND delay_ticks IS NULL AND retry_effects IS NULL) OR
                    (max_attempts IS NOT NULL AND max_attempts BETWEEN 1 AND 2147483647 AND
                     delay_ticks IS NOT NULL AND delay_ticks BETWEEN 1 AND 3155378975999999999 AND
                     retry_effects IS NOT NULL AND retry_effects IN (0, 1)))
            ) STRICT;
            PRAGMA user_version = {BindingSchemaVersion};
            """;
        command.Parameters.Clear();
        command.ExecuteNonQuery();
    }

    internal static void ValidateBindings(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'actor_schedule_bindings'";
        if (command.ExecuteScalar() is null)
            throw new InvalidOperationException("The schedule queue binding table is missing.");
        command.CommandText = """
            SELECT COUNT(*) FROM actor_schedule_bindings AS binding
            LEFT JOIN actor_schedule_state AS active
              ON active.application_id = binding.application_id AND active.name = binding.name
            WHERE active.revision IS NOT binding.revision COLLATE BINARY
            """;
        if (command.ExecuteScalar() is not 0L)
            throw new InvalidOperationException("A schedule queue binding references a different revision.");
    }

    private bool HasBinding(SqliteCommand command, long version, ActorSqliteScheduleDefinition definition)
    {
        if (version != BindingSchemaVersion) return false;
        command.CommandText = """
            SELECT 1 FROM actor_schedule_bindings
            WHERE application_id = $app AND name = $name
            """;
        BindSchedule(command, definition);
        return command.ExecuteScalar() is not null;
    }

    private QueueBinding? ReadBinding(SqliteCommand command, ActorSqliteScheduleDefinition definition)
    {
        command.CommandText = """
            SELECT target_id, implementation_id, contract, payload, max_attempts, delay_ticks, retry_effects
            FROM actor_schedule_bindings WHERE application_id = $app AND name = $name AND revision = $revision
            """;
        BindSchedule(command, definition);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        var retry = reader.IsDBNull(4)
            ? null
            : new ActorSqliteRetryPolicy(reader.GetInt32(4), TimeSpan.FromTicks(reader.GetInt64(5)), reader.GetBoolean(6));
        return new(reader.GetString(0), reader.GetString(1), reader.GetFieldValue<byte[]>(2),
            reader.GetFieldValue<byte[]>(3), retry);
    }

    private void WriteBinding(SqliteCommand command, ActorSqliteScheduleDefinition definition, QueueBinding binding)
    {
        command.CommandText = """
            INSERT INTO actor_schedule_bindings (application_id, name, revision, target_id, implementation_id,
                contract, payload, max_attempts, delay_ticks, retry_effects)
            VALUES ($app, $name, $revision, $target, $implementation, $contract, $payload, $attempts, $delay, $effects)
            """;
        BindSchedule(command, definition);
        command.Parameters.AddWithValue("$target", binding.Target);
        command.Parameters.AddWithValue("$implementation", binding.Implementation);
        command.Parameters.AddWithValue("$contract", binding.Contract);
        command.Parameters.AddWithValue("$payload", binding.Payload);
        command.Parameters.AddWithValue("$attempts", (object?)binding.Retry?.MaxAttempts ?? DBNull.Value);
        command.Parameters.AddWithValue("$delay", (object?)binding.Retry?.Delay.Ticks ?? DBNull.Value);
        command.Parameters.AddWithValue("$effects", (object?)binding.Retry?.RetryEffects ?? DBNull.Value);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("SQLite did not write the schedule queue binding.");
    }

    private void DeleteBinding(SqliteCommand command, ActorSqliteScheduleDefinition definition)
    {
        command.CommandText = """
            DELETE FROM actor_schedule_bindings
            WHERE application_id = $app AND name = $name AND revision = $revision
            """;
        BindSchedule(command, definition);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("SQLite did not remove the retired schedule queue binding.");
    }
}
