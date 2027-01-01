using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace DSharp.Runtime.Sqlite;

internal sealed class ActorSqliteOutcomeUncertainException(ActorSqliteLease lease, Exception cause)
    : Exception("The SQLite outcome acknowledgement is uncertain. Inspect the retained attempt exit.", cause)
{
    internal ActorSqliteLease Lease { get; } = lease;
}

internal sealed partial class ActorSqliteTargetedOwnership
{
    internal bool Complete<T>(ActorSqliteLease owner, TargetedJsonContract<T> contract, T value)
    {
        ValidateObservation(owner);
        ArgumentNullException.ThrowIfNull(contract);
        return CommitExit(owner, contract.Encode(value), contract.Metadata.Bytes, fault: null, retryDelay: null);
    }

    internal bool CompleteEncoded(ActorSqliteLease owner, TargetedCompletion completion)
    {
        ValidateObservation(owner);
        return CommitExit(owner, completion.Payload, completion.ContractMetadata, fault: null, retryDelay: null);
    }

    // The trusted caller validates and pins the detached requests before entering the store.
    internal bool CompleteWithTargetedFollowUps<T>(ActorSqliteLease owner, TargetedJsonContract<T> contract, T value,
        TargetedFollowUp[] followUps)
    {
        ValidateObservation(owner);
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(followUps);
        var snapshot = (TargetedFollowUp[])followUps.Clone();
        if (snapshot.Length == 0)
            throw new ArgumentException("At least one targeted follow-up is required.", nameof(followUps));
        foreach (var followUp in snapshot)
        {
            if (followUp?.Request is not { Operation: TargetedOperation.Dispatch } request ||
                request.ApplicationId != applicationId || request.PublicTargetKey is not null ||
                request.BehaviorOptions.Length != 0 || followUp.InvocationId == Guid.Empty)
                throw new ArgumentException("Each follow-up must be an eligible targeted Dispatch in the same application.",
                    nameof(followUps));
            CheckedTargetedIdentity.Validate(request.SubmissionId);
            CheckedTargetedIdentity.Validate(request.RequestedTarget);
            CheckedTargetedIdentity.Validate(followUp.SelectedImplementation);
        }
        return CommitExit(owner, contract.Encode(value), contract.Metadata.Bytes, fault: null, retryDelay: null,
            followUps: snapshot);
    }

    internal bool ReportFault<T>(ActorSqliteLease owner, AttemptObservation<T> attempt,
        Guid? originInvocationId = null, TimeSpan? retryDelay = null)
    {
        ValidateObservation(owner);
        if (retryDelay < TimeSpan.Zero || retryDelay == TimeSpan.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(retryDelay), "A finite nonnegative retry delay is required.");
        var fault = NormalizedFaultReport.FromAttempt(attempt, originInvocationId);
        return CommitExit(owner, [], "dsharp-runtime-fault-1"u8.ToArray(), fault, retryDelay);
    }

    internal bool ReportExecutionFault<T>(ActorSqliteLease owner, AttemptObservation<T> attempt, bool cancelled)
    {
        ValidateObservation(owner);
        return CommitExit(owner, [], "dsharp-runtime-fault-1"u8.ToArray(),
            NormalizedFaultReport.FromAttempt(attempt, null), retryDelay: null,
            suppressRetry: cancelled || publicationDelivery);
    }

    private bool CommitExit(ActorSqliteLease owner, byte[] payload, byte[] contract,
        NormalizedFaultReport? fault, TimeSpan? retryDelay, bool suppressRetry = false, TargetedFollowUp[]? followUps = null)
    {
        var committing = false;
        try
        {
            using (var connection = ActorSqliteDatabase.OpenBound(path, applicationId))
            using (var transaction = connection.BeginTransaction(deferred: false))
            {
                var current = ReadRunning(connection, transaction, owner.InvocationId);
                if (current is null || current.Value.Lease.AttemptId != owner.AttemptId || current.Value.Lease.Token != owner.Token)
                    return false;

                var now = ActorSqliteOwnershipClock.Observe(connection, transaction, clock);
                var lease = current.Value.Lease;
                if (now >= lease.UntilUtcTicks)
                {
                    // Keep the committed clock floor against a later backward observation.
                    transaction.Commit();
                    return false;
                }
                // A publication stores the input contract only. The trusted
                // caller supplies the detached result codec, with no awaiting caller.
                if (fault is null && !publicationDelivery)
                    RequireResultContract(connection, transaction, owner.InvocationId, contract);
                if (followUps is not null && !current.Value.Cancelled)
                    ActorSqliteTargetedIntake.WriteFollowUps(connection, transaction, owner.InvocationId, followUps, now, retryPolicies);
                using var command = ForInvocation(connection, transaction, owner.InvocationId);
                long? eligibleAt = null;
                if (fault is not null && !current.Value.Cancelled && !suppressRetry)
                {
                    var policy = ActorSqliteRetryStore.Read(command);
                    if (policy is not null)
                        eligibleAt = fault.IsTransientExecution ? ActorSqliteRetryStore.NextEligibility(command, policy, now) : null;
                    else if (retryDelay is { } delay)
                        eligibleAt = ActorSqliteOwnershipClock.Deadline(now, delay);
                }
                BindLease(command, lease);
                WriteExit(command, payload, contract, fault);
                if (eligibleAt is { } next)
                    ReleaseForRetry(command, next, "reported_fault");
                else
                    SetTerminal(command, current.Value.Cancelled ? "cancelled" : fault is null ? "completed" : "failed_reported_fault");

                beforeOutcomeCommit?.Invoke();
                committing = true;
                transaction.Commit();
            }
            afterOutcomeCommit?.Invoke();
            return true;
        }
        catch (Exception error) when (committing)
        {
            throw new ActorSqliteOutcomeUncertainException(owner, error);
        }
    }

    private void RequireResultContract(SqliteConnection connection, SqliteTransaction transaction,
        string invocationId, byte[] contract)
    {
        using var command = ForInvocation(connection, transaction, invocationId);
        command.CommandText = """
            SELECT s.contract FROM actor_invocations AS i
            JOIN actor_submissions AS s USING (application_id, submission_id)
            WHERE i.application_id = $app AND i.invocation_id = $invocation
            """;
        if (command.ExecuteScalar() is byte[] encoded)
        {
            try
            {
                if (JsonSerializer.Deserialize<byte[][]>(encoded) is [ { Length: > 0 }, { Length: > 0 } declared ] &&
                    declared.AsSpan().SequenceEqual(contract)) return;
            }
            catch (JsonException)
            {
                throw new InvalidOperationException("The accepted result contract metadata is invalid.");
            }
        }
        throw new InvalidOperationException("The result contract does not match the accepted invocation.");
    }

    private static void WriteExit(SqliteCommand command, byte[] payload, byte[] contract, NormalizedFaultReport? fault)
    {
        command.CommandText = """
            INSERT INTO actor_attempt_exits (application_id, invocation_id, attempt_id, outcome_kind,
                payload, contract, origin_invocation_id, report_present, report_origin_invocation_id)
            VALUES ($app, $invocation, $attempt, $kind, $payload, $contract, $origin, $report, $origin)
            """;
        command.Parameters.AddWithValue("$kind", fault is null ? "normal" : "reported_fault");
        command.Parameters.AddWithValue("$payload", payload);
        command.Parameters.AddWithValue("$contract", contract);
        command.Parameters.AddWithValue("$origin", (object?)fault?.OriginInvocationId?.ToString("D") ?? DBNull.Value);
        command.Parameters.AddWithValue("$report", fault is null ? 0 : 1);
        RequireChanges(command, 1);
        if (fault is null) return;

        command.CommandText = """
            INSERT INTO actor_fault_observations (application_id, invocation_id, attempt_id, ordinal,
                classification, diagnostic, metadata)
            VALUES ($app, $invocation, $attempt, $ordinal, $classification, $diagnostic, $metadata)
            """;
        var ordinal = command.Parameters.AddWithValue("$ordinal", 0);
        var classification = command.Parameters.AddWithValue("$classification", "");
        var diagnostic = command.Parameters.AddWithValue("$diagnostic", Array.Empty<byte>());
        var metadata = command.Parameters.AddWithValue("$metadata", Array.Empty<byte>());
        if (fault.Primary is { } primary) WriteObservation(-1, primary);
        for (var index = 0; index < fault.Cleanup.Count; index++) WriteObservation(index, fault.Cleanup[index]);

        void WriteObservation(int index, NormalizedFaultObservation observation)
        {
            ordinal.Value = index;
            classification.Value = observation.Classification;
            diagnostic.Value = observation.Diagnostic;
            metadata.Value = observation.Metadata;
            RequireChanges(command, 1);
        }
    }

    private static void SetTerminal(SqliteCommand command, string state)
    {
        command.CommandText = """
            UPDATE actor_invocation_lifecycle SET state = $state
            WHERE application_id = $app AND invocation_id = $invocation
            """;
        command.Parameters.AddWithValue("$state", state);
        RequireChanges(command, 1);
    }

    private static void ReleaseForRetry(SqliteCommand command, long eligibleAt, string kind)
    {
        command.CommandText = """
            INSERT INTO actor_attempt_recoveries (application_id, invocation_id, ordinal, attempt_id,
                token_id, lease_until_utc_ticks, eligible_at_utc_ticks, kind)
            VALUES ($app, $invocation, COALESCE((SELECT MAX(ordinal) FROM actor_attempt_recoveries
                WHERE application_id = $app AND invocation_id = $invocation), -1) + 1,
                $attempt, $token, $until, $eligibleAt, $recoveryKind);
            UPDATE actor_invocation_lifecycle SET state = 'eligible', eligibility_version = eligibility_version + 1,
                eligible_at_utc_ticks = $eligibleAt, attempt_id = NULL, token_id = NULL, lease_until_utc_ticks = NULL
            WHERE application_id = $app AND invocation_id = $invocation;
            """;
        command.Parameters.AddWithValue("$eligibleAt", eligibleAt);
        command.Parameters.AddWithValue("$recoveryKind", kind);
        RequireChanges(command, 2);
    }
}
