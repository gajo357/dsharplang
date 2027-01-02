using System.Collections.Frozen;
using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

internal sealed class ActorSqliteTargetedIntake : ICheckedPublicationIntakeStore
{
    private readonly string path;
    private readonly string applicationId;
    private readonly TimeProvider clock;
    private readonly Action? afterCommit;
    private readonly FrozenDictionary<string, ActorSqliteRetryPolicy> retryPolicies;

    internal ActorSqliteTargetedIntake(string path, string applicationId, TimeSpan retentionHorizon,
        TimeProvider? clock = null, Action? afterCommit = null,
        IReadOnlyDictionary<string, ActorSqliteRetryPolicy>? retryPolicies = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ActorSqliteApplicationBinding.ValidateApplicationId(applicationId);
        if (retentionHorizon <= TimeSpan.Zero || retentionHorizon == TimeSpan.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(retentionHorizon), "A finite positive submission retention horizon is required.");
        this.path = path;
        this.applicationId = applicationId;
        RetentionHorizon = retentionHorizon;
        this.clock = clock ?? TimeProvider.System;
        this.afterCommit = afterCommit;
        this.retryPolicies = retryPolicies?.ToFrozenDictionary(StringComparer.Ordinal)
            ?? FrozenDictionary<string, ActorSqliteRetryPolicy>.Empty;
    }

    public TimeSpan RetentionHorizon { get; }

    public PublicationAcceptResult AcceptPublication(PublicationRequest request, Func<PublicationIntent[]> selectIntents) =>
        new ActorSqlitePublicationIntake(path, applicationId, afterCommit: afterCommit, retryPolicies: retryPolicies)
            .Accept(request, Guid.NewGuid(), selectIntents);

    internal IReadOnlyList<Guid> ExpandPendingPublications(int limit, CancellationToken cancellationToken = default) =>
        new ActorSqlitePublicationExpansion(path, applicationId, clock).ExpandPending(limit, cancellationToken);

    internal ActorSqliteTargetedOwnership OpenOwnership(TimeSpan leasePeriod, bool publicationDelivery = false) =>
        new(path, applicationId, leasePeriod, clock, retryPolicies: publicationDelivery ? null : retryPolicies,
            publicationDelivery: publicationDelivery);

    internal ActorSqlitePublicationOwnership OpenPublicationOwnership(TimeSpan leasePeriod) =>
        new(path, applicationId, leasePeriod, clock);

    internal ActorSqliteScheduleState InitializeSchedule<TResource>(CheckedApplicationHost<TResource> host,
        string name, CancellationToken cancellationToken = default) where TResource : class
    {
        var (schedule, retry) = ResolveSchedule(host, name, cancellationToken);
        return new ActorSqliteScheduleStore(path, applicationId).InitializeBound(schedule, retry, cancellationToken);
    }

    internal ActorSqliteScheduleStore.BoundRecovery BeginScheduleRecovery<TResource>(CheckedApplicationHost<TResource> host,
        string name, DateTimeOffset cutoff, CancellationToken cancellationToken = default) where TResource : class
    {
        var (schedule, retry) = ResolveSchedule(host, name, cancellationToken);
        return new(new ActorSqliteScheduleStore(path, applicationId), schedule, retry, cutoff, cancellationToken);
    }

    // The trusted caller establishes continuous observation through the supplied cutoff.
    internal ActorSqliteScheduleStore.BoundLive BeginLiveSchedule<TResource>(CheckedApplicationHost<TResource> host,
        string name, DateTimeOffset cutoff, int batchLimit, CancellationToken cancellationToken = default) where TResource : class
    {
        var (schedule, retry) = ResolveSchedule(host, name, cancellationToken);
        return new(new ActorSqliteScheduleStore(path, applicationId), schedule, retry, cutoff, batchLimit, cancellationToken);
    }

    internal ActorSqliteScheduleDriver CreateScheduleDriver<TResource>(CheckedApplicationHost<TResource> host,
        string name, int batchLimit) where TResource : class
    {
        var (schedule, retry) = ResolveSchedule(host, name, CancellationToken.None);
        return new(new ActorSqliteScheduleStore(path, applicationId, afterCommit: afterCommit), this, schedule, retry,
            clock, batchLimit, () => ReferenceEquals(host.GetSchedule(name, this), schedule));
    }

    internal ActorSqliteScheduleWake CreateScheduleWake<TResource>(CheckedApplicationHost<TResource> host,
        string name, int batchLimit, int evaluationBudget) where TResource : class =>
        new(CreateScheduleDriver(host, name, batchLimit), evaluationBudget);

    internal bool ActivateObservedScheduleReplacement<TResource>(ActorSqliteScheduleDriver previous,
        CheckedApplicationHost<TResource> host, string name, CancellationToken cancellationToken = default) where TResource : class
    {
        ArgumentNullException.ThrowIfNull(previous);
        var (schedule, retry) = ResolveSchedule(host, name, cancellationToken);
        return previous.ActivateReplacement(this, schedule, retry, cancellationToken);
    }

    internal bool ActivateWakingScheduleReplacement<TResource>(ActorSqliteScheduleWake previous,
        ActorSqliteScheduleWake.Observation observation, CheckedApplicationHost<TResource> host,
        string name, CancellationToken cancellationToken = default) where TResource : class
    {
        ArgumentNullException.ThrowIfNull(previous);
        var (schedule, retry) = ResolveSchedule(host, name, cancellationToken);
        return previous.TryActivateReplacement(observation, this, schedule, retry, cancellationToken);
    }

    internal bool ActivateScheduleRevision<TResource>(ActorSqliteScheduleStore.BoundRecovery previous,
        CheckedApplicationHost<TResource> host, string name, CancellationToken cancellationToken = default) where TResource : class
    {
        ArgumentNullException.ThrowIfNull(previous);
        var (schedule, retry) = ResolveSchedule(host, name, cancellationToken);
        return previous.Activate(new ActorSqliteScheduleStore(path, applicationId), schedule, retry, cancellationToken);
    }

    internal bool DeactivateSchedule<TResource>(CheckedApplicationHost<TResource> host,
        string name, DateTimeOffset boundary, CancellationToken cancellationToken = default) where TResource : class
    {
        var (schedule, retry) = ResolveSchedule(host, name, cancellationToken);
        return new ActorSqliteScheduleStore(path, applicationId).DeactivateBound(schedule, retry, boundary, cancellationToken);
    }

    private (FrozenHostSchedule Schedule, ActorSqliteRetryPolicy? Retry) ResolveSchedule<TResource>(
        CheckedApplicationHost<TResource> host, string name, CancellationToken cancellationToken) where TResource : class
    {
        ArgumentNullException.ThrowIfNull(host);
        CheckedTargetedIdentity.Validate(name);
        cancellationToken.ThrowIfCancellationRequested();
        var schedule = host.GetSchedule(name, this)
            ?? throw new InvalidOperationException("The ready host has no schedule binding for this SQLite intake.");
        retryPolicies.TryGetValue(schedule.PublicTargetId, out var retry);
        return (schedule, retry);
    }

    public void ValidateReady(string expectedApplicationId) => ValidateReady(expectedApplicationId, null);

    public void ValidateReady(string expectedApplicationId, IReadOnlySet<string>? publicTargetIds)
    {
        if (expectedApplicationId != applicationId)
            throw new InvalidOperationException("The configured store belongs to a different application.");
        using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
        if (retryPolicies.Count == 0) return;
        var now = clock.GetUtcNow().UtcTicks;
        foreach (var (target, policy) in retryPolicies)
        {
            CheckedTargetedIdentity.Validate(target);
            if (publicTargetIds is not null && !publicTargetIds.Contains(target))
                throw new InvalidOperationException("A retry policy must reference a registered public target.");
            ArgumentNullException.ThrowIfNull(policy);
            policy.Validate(now);
        }
        ActorSqliteApplicationBinding.EnableOwnership(connection, applicationId, enableRetry: true);
    }

    public Guid Accept(TargetedRequest request, Func<string?> selectImplementation, TargetedParentFence? parent)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(selectImplementation);
        if (request.ApplicationId != applicationId || request.PublicTargetKey is not null || request.BehaviorOptions.Length != 0)
            throw Reject(TargetedIntakeProblem.UnsupportedOperation, request);
        if (request.Operation == TargetedOperation.Dispatch ? parent is not null :
            parent is null || parent.InvocationId != request.ParentInvocationId || parent.AttemptId != request.ParentAttemptId)
            throw Reject(TargetedIntakeProblem.ParentNotOwned, request);

        var committing = false;
        try
        {
            using var connection = ActorSqliteDatabase.OpenBound(path, applicationId);
            using var transaction = connection.BeginTransaction(deferred: false);
            if (ReadRetained(connection, transaction, request) is { } retained) return retained.InvocationId;

            var selected = selectImplementation() ?? throw Reject(TargetedIntakeProblem.UnknownTarget, request);
            var now = ActorSqliteOwnershipClock.IsEnabled(connection, transaction)
                ? ActorSqliteOwnershipClock.Observe(connection, transaction, clock)
                : clock.GetUtcNow().UtcTicks;
            if (parent is not null && !OwnsParent(connection, transaction, parent, now))
                throw Reject(TargetedIntakeProblem.ParentNotOwned, request);

            var invocation = Guid.NewGuid();
            retryPolicies.TryGetValue(request.RequestedTarget, out var policy);
            WriteAcceptance(connection, transaction, request, selected, invocation.ToString("D"), now, policy);
            committing = true;
            transaction.Commit();
            afterCommit?.Invoke();
            return invocation;
        }
        catch (TargetedIntakeException) when (!committing) { throw; }
        catch (Exception)
        {
            throw Reject(committing ? TargetedIntakeProblem.AcknowledgementUnknown : TargetedIntakeProblem.StoreUnavailable, request);
        }
    }

    private static (Guid InvocationId, string SelectedImplementation)? ReadRetained(
        SqliteConnection connection, SqliteTransaction transaction, TargetedRequest request)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT s.kind, s.contract, s.payload, s.options, i.invocation_id, i.requested_actor_id,
                   i.operation, i.parent_invocation_id, i.parent_attempt_id, i.target_key, l.invocation_id, i.selected_actor_id
            FROM actor_submissions AS s
            LEFT JOIN actor_invocations AS i ON i.application_id = s.application_id AND i.submission_id = s.submission_id
            LEFT JOIN actor_invocation_lifecycle AS l ON l.application_id = i.application_id AND l.invocation_id = i.invocation_id
            WHERE s.application_id = $app AND s.submission_id = $submission
            """;
        command.Parameters.AddWithValue("$app", request.ApplicationId);
        command.Parameters.AddWithValue("$submission", request.SubmissionId);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        if (reader.GetString(0) != "targeted") throw Reject(TargetedIntakeProblem.Conflict, request);
        if (reader.IsDBNull(4) || reader.IsDBNull(10) || !Guid.TryParseExact(reader.GetString(4), "D", out var invocation))
            throw Reject(TargetedIntakeProblem.StoreUnavailable, request);

        var stored = new TargetedRequest(request.ApplicationId, request.SubmissionId,
            reader.GetString(6) == "dispatch" ? TargetedOperation.Dispatch : TargetedOperation.Invoke,
            reader.GetString(5), reader.GetFieldValue<byte[]>(2), reader.GetFieldValue<byte[]>(1), reader.GetFieldValue<byte[]>(3),
            reader.IsDBNull(7) ? null : reader.GetString(7), reader.IsDBNull(8) ? null : reader.GetString(8),
            reader.IsDBNull(9) ? null : reader.GetFieldValue<byte[]>(9));
        if (!request.SameRequest(stored)) throw Reject(TargetedIntakeProblem.Conflict, request);
        return (invocation, reader.GetString(11));
    }

    internal static void WriteFollowUps(SqliteConnection connection, SqliteTransaction transaction, string completingInvocation,
        TargetedFollowUp[] followUps, long now, IReadOnlyDictionary<string, ActorSqliteRetryPolicy> retryPolicies)
    {
        foreach (var followUp in followUps)
        {
            var request = followUp.Request;
            var invocation = followUp.InvocationId.ToString("D");
            if (invocation == completingInvocation) throw Reject(TargetedIntakeProblem.Conflict, request);
            if (ReadRetained(connection, transaction, request) is { } retained)
            {
                if (retained.InvocationId != followUp.InvocationId ||
                    retained.SelectedImplementation != followUp.SelectedImplementation)
                    throw Reject(TargetedIntakeProblem.Conflict, request);
                continue;
            }

            using var existing = connection.CreateCommand();
            existing.Transaction = transaction;
            existing.CommandText = """
                SELECT 1 FROM actor_invocations WHERE application_id = $app AND invocation_id = $invocation
                """;
            existing.Parameters.AddWithValue("$app", request.ApplicationId);
            existing.Parameters.AddWithValue("$invocation", invocation);
            if (existing.ExecuteScalar() is not null) throw Reject(TargetedIntakeProblem.Conflict, request);

            retryPolicies.TryGetValue(request.RequestedTarget, out var policy);
            WriteAcceptance(connection, transaction, request, followUp.SelectedImplementation, invocation, now, policy);
        }
    }

    private bool OwnsParent(SqliteConnection connection, SqliteTransaction transaction, TargetedParentFence parent, long now)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT 1 FROM actor_invocation_lifecycle
            WHERE application_id = $app AND invocation_id = $parent AND state = 'running' AND attempt_id = $attempt
                AND token_id = $token AND lease_until_utc_ticks > $now AND cancellation_requested = 0
            """;
        command.Parameters.AddWithValue("$app", applicationId);
        command.Parameters.AddWithValue("$parent", parent.InvocationId);
        command.Parameters.AddWithValue("$attempt", parent.AttemptId);
        command.Parameters.AddWithValue("$token", parent.Token);
        command.Parameters.AddWithValue("$now", now);
        return command.ExecuteScalar() is not null;
    }

    internal static void WriteAcceptance(SqliteConnection connection, SqliteTransaction transaction, TargetedRequest request,
        string selected, string invocation, long now, ActorSqliteRetryPolicy? policy)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO actor_submissions (application_id, submission_id, kind, contract, payload, options)
                VALUES ($app, $submission, 'targeted', $contract, $payload, $options);
            INSERT INTO actor_invocations (application_id, invocation_id, submission_id, requested_actor_id,
                selected_actor_id, operation, parent_invocation_id, parent_attempt_id)
                VALUES ($app, $invocation, $submission, $requested, $selected, $operation, $parent, $attempt);
            INSERT INTO actor_invocation_lifecycle (application_id, invocation_id, state, eligibility_version,
                eligible_at_utc_ticks, cancellation_requested)
                VALUES ($app, $invocation, 'eligible', 0, $now, 0);
            """;
        command.Parameters.AddWithValue("$app", request.ApplicationId);
        command.Parameters.AddWithValue("$submission", request.SubmissionId);
        command.Parameters.AddWithValue("$contract", request.ContractMetadata);
        command.Parameters.AddWithValue("$payload", request.Payload);
        command.Parameters.AddWithValue("$options", request.BehaviorOptions);
        command.Parameters.AddWithValue("$invocation", invocation);
        command.Parameters.AddWithValue("$requested", request.RequestedTarget);
        command.Parameters.AddWithValue("$selected", selected);
        command.Parameters.AddWithValue("$operation", request.Operation == TargetedOperation.Dispatch ? "dispatch" : "invoke");
        command.Parameters.AddWithValue("$parent", (object?)request.ParentInvocationId ?? DBNull.Value);
        command.Parameters.AddWithValue("$attempt", (object?)request.ParentAttemptId ?? DBNull.Value);
        command.Parameters.AddWithValue("$now", now);
        if (command.ExecuteNonQuery() != 3) throw Reject(TargetedIntakeProblem.StoreUnavailable, request);
        if (policy is not null) ActorSqliteRetryStore.Write(command, policy);
    }

    private static TargetedIntakeException Reject(TargetedIntakeProblem problem, TargetedRequest request) =>
        new(problem, request.RequestedTarget);
}
