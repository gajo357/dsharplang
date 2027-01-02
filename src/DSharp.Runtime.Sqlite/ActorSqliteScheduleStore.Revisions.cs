using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

internal sealed partial class ActorSqliteScheduleStore
{
    internal const int RevisionSchemaVersion = 10;

    internal static bool HasRevisions(long version) => version is RevisionSchemaVersion or BindingSchemaVersion;

    // The completed old scan sets the activation boundary. The checked route and
    // payload belong to that old revision, including an occurrence at the cutoff.
    internal bool ActivateRevision<TMessage, TResult>(ActorSqliteScheduleRecovery recovery,
        string revision, string expression, string? zoneName, ScheduleRuleSnapshot? snapshot,
        ScheduleRecoveryPolicy policy, TargetedIntakeRoute<TMessage, TResult> previousRoute,
        TMessage previousMessage, ActorSqliteRetryPolicy? previousRetryPolicy = null,
        CancellationToken cancellationToken = default)
    {
        var selection = RequireCompletedSelection(recovery);
        cancellationToken.ThrowIfCancellationRequested();

        var initial = recovery.Initial;
        var boundary = recovery.Cutoff;
        if (boundary < initial.Progress || revision == initial.Definition.Revision)
            return false;
        var replacement = CheckDefinition(initial.Definition.Name, revision, expression, zoneName, snapshot,
            policy, boundary, out var calendar);
        calendar.EnsureCoverage(boundary.UtcTicks, boundary.UtcTicks);
        var binding = EncodeOccurrences(selection, previousRoute, previousMessage, previousRetryPolicy);
        var discardedTotal = checked(initial.DiscardedCount + selection.DiscardedCount);

        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: false);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var version = ReadVersion(command);
        if (!IsEnabled(version) || !MatchesState(command, initial) || HasBinding(command, version, initial.Definition))
            return false;
        if (HasRevisions(version) && IsRetired(command, replacement))
            return false;
        cancellationToken.ThrowIfCancellationRequested();

        EnsureRevisionSchema(command, version);
        WriteOccurrences(command, initial.Definition, selection.Occurrences, binding, cancellationToken);
        Retire(command, initial.Definition, boundary.UtcTicks, discardedTotal);
        ReplaceActive(command, initial, replacement);
        CommitScheduleTransaction(transaction, cancellationToken);
        return true;
    }

    private bool ActivateBoundRevision(ActorSqliteScheduleRecovery recovery, QueueBinding expected,
        FrozenHostSchedule schedule, ActorSqliteRetryPolicy? retry, CancellationToken cancellationToken)
    {
        var selection = RequireCompletedSelection(recovery);
        return ActivateBoundRevision(recovery.Initial, expected, schedule, retry, recovery.Cutoff,
            selection.Occurrences, selection.DiscardedCount, cancellationToken);
    }

    internal DateTimeOffset ReadBoundProgress(FrozenHostSchedule schedule, ActorSqliteRetryPolicy? retry,
        CancellationToken cancellationToken) => ReadBoundSnapshot(schedule, retry, cancellationToken).Initial.Progress;

    internal bool ActivateDrainedRevision(FrozenHostSchedule previous, ActorSqliteRetryPolicy? previousRetry,
        FrozenHostSchedule schedule, ActorSqliteRetryPolicy? retry, DateTimeOffset boundary,
        CancellationToken cancellationToken)
    {
        var (initial, expected) = ReadBoundSnapshot(previous, previousRetry, cancellationToken);
        return initial.Progress == boundary &&
            ActivateBoundRevision(initial, expected, schedule, retry, boundary, [], 0, cancellationToken);
    }

    private bool ActivateBoundRevision(ActorSqliteScheduleState initial, QueueBinding expected,
        FrozenHostSchedule schedule, ActorSqliteRetryPolicy? retry, DateTimeOffset boundary,
        IReadOnlyList<DateTimeOffset> occurrences, long discarded, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (replacement, binding) = BindingInputs(schedule, retry);
        if (replacement.Name != initial.Definition.Name)
            throw Incompatible(schedule, "schedule name");
        if (replacement.ActivatedAt != boundary)
            throw Incompatible(schedule, "activation boundary");
        if (boundary < initial.Progress || replacement.Revision == initial.Definition.Revision)
            return false;
        schedule.Calendar.EnsureCoverage(boundary.UtcTicks, boundary.UtcTicks);
        retry?.Validate(boundary.UtcTicks);

        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: false);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        if (ReadMatchingBinding(command, initial, expected) is not { } current || IsRetired(command, replacement))
            return false;
        cancellationToken.ThrowIfCancellationRequested();

        var discardedTotal = checked(initial.DiscardedCount + discarded);
        if (occurrences.Count != 0) current.Retry?.Validate(boundary.UtcTicks);
        WriteOccurrences(command, initial.Definition, occurrences, current, cancellationToken);
        Retire(command, initial.Definition, boundary.UtcTicks, discardedTotal);
        ReplaceActive(command, initial, replacement);
        DeleteBinding(command, initial.Definition);
        WriteBinding(command, replacement, binding);
        CommitScheduleTransaction(transaction, cancellationToken);
        return true;
    }

    internal bool Deactivate(string name, string revision, DateTimeOffset boundary,
        CancellationToken cancellationToken = default) =>
        DeactivateRevision(name, revision, boundary, null, cancellationToken);

    internal bool DeactivateBound(FrozenHostSchedule schedule, ActorSqliteRetryPolicy? retry, DateTimeOffset boundary,
        CancellationToken cancellationToken = default)
    {
        var expected = BindingInputs(schedule, retry);
        return DeactivateRevision(expected.Definition.Name, expected.Definition.Revision, boundary, expected, cancellationToken);
    }

    private bool DeactivateRevision(string name, string revision, DateTimeOffset boundary,
        (ActorSqliteScheduleDefinition Definition, QueueBinding Binding)? expected, CancellationToken cancellationToken)
    {
        CheckedTargetedIdentity.Validate(name);
        CheckedTargetedIdentity.Validate(revision);
        if (boundary.Offset != TimeSpan.Zero)
            throw new ArgumentException("Schedule deactivation must be in UTC.", nameof(boundary));
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: false);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var version = ReadVersion(command);
        if (!IsEnabled(version) || ReadState(command, name) is not { } active ||
            active.Definition.Revision != revision || boundary < active.Progress)
            return false;
        if (expected is { } bound && (version != BindingSchemaVersion ||
            !MatchesDefinition(active.Definition, bound.Definition) ||
            ReadExactBinding(command, bound.Definition, bound.Binding) is null))
            return false;
        cancellationToken.ThrowIfCancellationRequested();

        EnsureRevisionSchema(command, version);
        // Removal abandons unmaterialized work through the boundary. Keep the
        // existing discard count, occurrence identities and queued invocations.
        Retire(command, active.Definition, boundary.UtcTicks, active.DiscardedCount);
        command.CommandText = """
            DELETE FROM actor_schedule_state
            WHERE application_id = $app AND name = $name AND revision = $revision
            """;
        BindSchedule(command, active.Definition);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("SQLite did not remove the active schedule revision.");
        CommitScheduleTransaction(transaction, cancellationToken);
        return true;
    }

    private static void EnsureRevisionSchema(SqliteCommand command, long version)
    {
        if (version == SchemaVersion) CreateOccurrences(command);
        if (!HasRevisions(version)) CreateRetiredRevisions(command);
    }

    private static void CreateRetiredRevisions(SqliteCommand command)
    {
        command.CommandText = $"""
            CREATE TABLE actor_schedule_retired_revisions (
                application_id TEXT NOT NULL CHECK (length(application_id) > 0),
                name TEXT NOT NULL CHECK (length(name) > 0),
                revision TEXT NOT NULL CHECK (length(revision) > 0),
                finalized_utc_ticks INTEGER NOT NULL CHECK (finalized_utc_ticks BETWEEN 0 AND 3155378975999999999),
                discarded_count INTEGER NOT NULL CHECK (discarded_count >= 0),
                PRIMARY KEY (application_id, name, revision)
            ) STRICT;
            PRAGMA user_version = {RevisionSchemaVersion};
            """;
        command.Parameters.Clear();
        command.ExecuteNonQuery();
    }

    internal static void ValidateRetiredRevisions(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'actor_schedule_retired_revisions'
            """;
        if (command.ExecuteScalar() is null)
            throw new InvalidOperationException("The retired schedule revisions table is missing.");
    }

    private bool IsRetired(SqliteCommand command, ActorSqliteScheduleDefinition definition)
    {
        command.CommandText = """
            SELECT 1 FROM actor_schedule_retired_revisions
            WHERE application_id = $app AND name = $name AND revision = $revision
            """;
        BindSchedule(command, definition);
        return command.ExecuteScalar() is not null;
    }

    private bool ConflictsWithRetirement(SqliteCommand command, ActorSqliteScheduleDefinition definition)
    {
        command.CommandText = """
            SELECT 1 FROM actor_schedule_retired_revisions
            WHERE application_id = $app AND name = $name
              AND (revision = $revision OR finalized_utc_ticks > $activation)
            LIMIT 1
            """;
        BindSchedule(command, definition);
        command.Parameters.AddWithValue("$activation", definition.ActivatedAt.UtcTicks);
        return command.ExecuteScalar() is not null;
    }

    private void Retire(SqliteCommand command, ActorSqliteScheduleDefinition definition, long boundary, long discardedTotal)
    {
        command.CommandText = """
            INSERT INTO actor_schedule_retired_revisions (application_id, name, revision, finalized_utc_ticks, discarded_count)
            VALUES ($app, $name, $revision, $boundary, $discards)
            """;
        BindSchedule(command, definition);
        command.Parameters.AddWithValue("$boundary", boundary);
        command.Parameters.AddWithValue("$discards", discardedTotal);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("SQLite did not retire the schedule revision.");
    }

    private void ReplaceActive(SqliteCommand command, ActorSqliteScheduleState initial,
        ActorSqliteScheduleDefinition replacement)
    {
        command.CommandText = """
            UPDATE actor_schedule_state SET revision = $revision, expression = $expression, canonical_zone = $zone,
                rule_release = $release, rule_fingerprint = $fingerprint, missed_policy = $policy,
                maximum_count = $count, maximum_age_ticks = $age, activated_utc_ticks = $activation,
                progress_utc_ticks = $activation, discarded_count = 0
            WHERE application_id = $app AND name = $name AND revision = $previous_revision
              AND progress_utc_ticks = $previous_progress AND discarded_count = $previous_discards
            """;
        BindDefinition(command, replacement);
        command.Parameters.AddWithValue("$previous_revision", initial.Definition.Revision);
        command.Parameters.AddWithValue("$previous_progress", initial.Progress.UtcTicks);
        command.Parameters.AddWithValue("$previous_discards", initial.DiscardedCount);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("SQLite did not replace the active schedule revision.");
    }
}
