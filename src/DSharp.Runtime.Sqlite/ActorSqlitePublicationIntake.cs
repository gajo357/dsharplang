using System.Runtime.ExceptionServices;
using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

internal sealed class ActorSqlitePublicationUncertainException(Exception cause)
    : PublicationStoreUncertainException(cause);

// Owns the publication and its durable intents. Expansion into invocations
// and registry validation belong to the callers on either side of this store.
internal sealed class ActorSqlitePublicationIntake(
    string path, string applicationId, Action? beforeCommit = null, Action? afterCommit = null,
    IReadOnlyDictionary<string, ActorSqliteRetryPolicy>? retryPolicies = null)
{
    internal PublicationProbeResult Probe(PublicationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ApplicationId != applicationId)
            throw new ArgumentException("The publication belongs to a different application.", nameof(request));
        CheckedTargetedIdentity.Validate(request.SubmissionId);
        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        using var transaction = connection.BeginTransaction(deferred: true);
        return ReadRetained(connection, transaction, request);
    }

    internal PublicationAcceptResult Accept(
        PublicationRequest request, Guid publicationId, Func<PublicationIntent[]> selectIntents)
    {
        if (RetainedResult(Probe(request)) is { } retained) return retained;

        // Routing can call host code. It must run outside the write transaction.
        PublicationIntent[]? intents = null;
        ExceptionDispatchInfo? validationFailure = null;
        try
        {
            if (publicationId == Guid.Empty)
                throw new ArgumentException("A new publication requires a nonempty identity.", nameof(publicationId));
            ArgumentNullException.ThrowIfNull(selectIntents);
            intents = Snapshot(selectIntents());
        }
        catch (Exception error)
        {
            validationFailure = ExceptionDispatchInfo.Capture(error);
        }

        var committing = false;
        try
        {
            PublicationRecord record;
            using (var connection = ActorSqliteDatabase.OpenBound(path, applicationId))
            using (var transaction = connection.BeginTransaction(deferred: false))
            {
                // Another writer may have accepted this submission during routing.
                if (RetainedResult(ReadRetained(connection, transaction, request)) is { } winner) return winner;
                validationFailure?.Throw();
                record = new PublicationRecord(request, publicationId, intents!);
                if (!Write(connection, transaction, record))
                    return new(PublicationAcceptKind.PublicationIdCollision, null);
                if (retryPolicies is { Count: > 0 })
                    ActorSqlitePublicationRetryStore.Write(connection, transaction, record, retryPolicies);
                beforeCommit?.Invoke();
                committing = true;
                transaction.Commit();
            }
            afterCommit?.Invoke();
            return new(PublicationAcceptKind.Created, record);
        }
        catch (Exception error) when (committing)
        {
            throw new ActorSqlitePublicationUncertainException(error);
        }
    }

    private static PublicationAcceptResult? RetainedResult(PublicationProbeResult probe) => probe.Kind switch
    {
        SubmissionProbeKind.Absent => null,
        SubmissionProbeKind.Existing => new(PublicationAcceptKind.Existing, probe.Record),
        _ => new(PublicationAcceptKind.Conflict, null)
    };

    private static PublicationIntent[] Snapshot(PublicationIntent[] source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var intents = (PublicationIntent[])source.Clone();
        var subscriptions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var intent in intents)
        {
            ArgumentNullException.ThrowIfNull(intent);
            CheckedTargetedIdentity.Validate(intent.SubscriptionId);
            CheckedTargetedIdentity.Validate(intent.PublicTarget);
            CheckedTargetedIdentity.Validate(intent.SelectedImplementation);
            if (!subscriptions.Add(intent.SubscriptionId))
                throw new ArgumentException("Publication subscription identities must be unique.", nameof(source));
        }
        Array.Sort(intents, CompareSubscriptions);
        return intents;
    }

    private static int CompareSubscriptions(PublicationIntent left, PublicationIntent right) =>
        StringComparer.Ordinal.Compare(left.SubscriptionId, right.SubscriptionId);

    private static PublicationProbeResult ReadRetained(
        SqliteConnection connection, SqliteTransaction transaction, PublicationRequest request)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT s.kind, s.payload, s.contract, s.options, p.publication_id
            FROM actor_submissions AS s
            LEFT JOIN actor_publications AS p USING (application_id, submission_id)
            WHERE s.application_id = $app AND s.submission_id = $submission
            """;
        command.Parameters.AddWithValue("$app", request.ApplicationId);
        command.Parameters.AddWithValue("$submission", request.SubmissionId);
        Guid publicationId;
        string storedId;
        PublicationRequest stored;
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read()) return new(SubmissionProbeKind.Absent, null);
            if (reader.GetString(0) != "publication") return new(SubmissionProbeKind.Conflict, null);
            if (reader.IsDBNull(4))
                throw new InvalidOperationException("The retained publication is missing.");
            storedId = reader.GetString(4);
            if (!Guid.TryParseExact(storedId, "D", out publicationId) || publicationId == Guid.Empty)
                throw new InvalidOperationException("The retained publication has no valid identity.");
            stored = new PublicationRequest(request.ApplicationId, request.SubmissionId,
                reader.GetFieldValue<byte[]>(1), reader.GetFieldValue<byte[]>(2), reader.GetFieldValue<byte[]>(3));
        }
        if (!request.SameRequest(stored)) return new(SubmissionProbeKind.Conflict, null);

        command.Parameters.Clear();
        command.CommandText = """
            SELECT subscription_id, requested_actor_id, selected_actor_id FROM actor_deliveries
            WHERE application_id = $app AND publication_id = $publication
            """;
        command.Parameters.AddWithValue("$app", request.ApplicationId);
        command.Parameters.AddWithValue("$publication", storedId);
        var intents = new List<PublicationIntent>();
        using var deliveries = command.ExecuteReader();
        while (deliveries.Read())
            intents.Add(new PublicationIntent(deliveries.GetString(0), deliveries.GetString(1), deliveries.GetString(2)));
        intents.Sort(CompareSubscriptions);
        return new(SubmissionProbeKind.Existing, new PublicationRecord(stored, publicationId, intents.ToArray()));
    }

    private static bool Write(SqliteConnection connection, SqliteTransaction transaction, PublicationRecord record)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT 1 FROM actor_publications WHERE application_id = $app AND publication_id = $publication
            """;
        var request = record.Request;
        command.Parameters.AddWithValue("$app", request.ApplicationId);
        command.Parameters.AddWithValue("$publication", record.PublicationId.ToString("D"));
        if (command.ExecuteScalar() is not null) return false;

        command.CommandText = """
            INSERT INTO actor_submissions (application_id, submission_id, kind, contract, payload, options)
                VALUES ($app, $submission, 'publication', $contract, $payload, $options);
            INSERT INTO actor_publications (application_id, publication_id, submission_id)
                VALUES ($app, $publication, $submission);
            """;
        command.Parameters.AddWithValue("$submission", request.SubmissionId);
        command.Parameters.AddWithValue("$contract", request.ContractMetadata);
        command.Parameters.AddWithValue("$payload", request.Payload);
        command.Parameters.AddWithValue("$options", request.BehaviorOptions);
        RequireWrites(command, 2);

        command.Parameters.Clear();
        command.CommandText = """
            INSERT INTO actor_deliveries (application_id, publication_id, subscription_id, requested_actor_id, selected_actor_id)
                VALUES ($app, $publication, $subscription, $target, $selected)
            """;
        command.Parameters.AddWithValue("$app", request.ApplicationId);
        command.Parameters.AddWithValue("$publication", record.PublicationId.ToString("D"));
        var subscription = command.Parameters.AddWithValue("$subscription", "");
        var target = command.Parameters.AddWithValue("$target", "");
        var selected = command.Parameters.AddWithValue("$selected", "");
        foreach (var intent in record.Intents)
        {
            subscription.Value = intent.SubscriptionId;
            target.Value = intent.PublicTarget;
            selected.Value = intent.SelectedImplementation;
            RequireWrites(command, 1);
        }
        return true;
    }

    private static void RequireWrites(SqliteCommand command, int expected)
    {
        if (command.ExecuteNonQuery() != expected)
            throw new InvalidOperationException("SQLite did not write the expected publication records.");
    }
}
