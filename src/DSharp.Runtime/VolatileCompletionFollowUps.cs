namespace DSharp.Runtime;

// A host-checked, selected targeted Dispatch with stable submission and invocation identities.
internal sealed record TargetedFollowUp(TargetedRequest Request, Guid InvocationId, string SelectedImplementation);

internal sealed partial class VolatileTargetedStore
{
    public AttemptTransitionResult CompleteWithFollowUps(string applicationId, string submissionId, Guid invocationId,
        Guid attemptId, Guid token, TargetedCompletion completion, ReadOnlySpan<TargetedFollowUp> followUps)
    {
        if (followUps.IsEmpty)
            throw new ArgumentException("At least one targeted follow-up is required.", nameof(followUps));

        // Snapshot the span before entering the store gate. The requests own their bytes.
        var snapshot = followUps.ToArray();
        foreach (var followUp in snapshot)
        {
            if (followUp?.Request is not { Operation: TargetedOperation.Dispatch } request ||
                !string.Equals(request.ApplicationId, applicationId, StringComparison.Ordinal))
                throw new ArgumentException("Each follow-up must be a targeted Dispatch in the same application.", nameof(followUps));
            ValidateIdentity(followUp.InvocationId, nameof(followUp.InvocationId));
            ArgumentException.ThrowIfNullOrWhiteSpace(followUp.SelectedImplementation);
        }

        return CompleteCore(applicationId, submissionId, invocationId, attemptId, token, completion, snapshot);
    }

    // Called under the shared gate after the completion fence. The reentrant
    // admission call uses the same key and invocation-ID namespaces as other submissions.
    private AttemptTransitionResult CommitCompletionAndFollowUps(TargetedOwnership current,
        TargetedOwnership completed, TargetedFollowUp[] followUps)
    {
        var success = new AttemptTransitionResult(AttemptTransitionStatus.Applied, completed);
        var inserted = new TargetedRecord[followUps.Length];
        var insertedCount = 0;
        var committed = false;
        try
        {
            foreach (var followUp in followUps)
            {
                var accepted = Accept(followUp.Request, followUp.InvocationId, followUp.SelectedImplementation);
                if (accepted.Kind == TargetedAcceptKind.Created)
                {
                    inserted[insertedCount++] = accepted.Record!;
                    continue;
                }

                if (accepted.Kind == TargetedAcceptKind.Existing && accepted.Record is { } existing &&
                    existing.InvocationId == followUp.InvocationId &&
                    string.Equals(existing.SelectedImplementation, followUp.SelectedImplementation, StringComparison.Ordinal))
                {
                    // The completing invocation cannot satisfy its own follow-up.
                    if (existing.InvocationId == current.Invocation.InvocationId)
                        return new(AttemptTransitionStatus.FollowUpIdentityCollision, current);
                    continue;
                }

                var status = accepted.Kind == TargetedAcceptKind.InvocationIdCollision
                    ? AttemptTransitionStatus.FollowUpIdentityCollision
                    : AttemptTransitionStatus.FollowUpConflict;
                return new(status, current);
            }

            ownerships[completed.Invocation.InvocationId] = completed;
            committed = true;
            return success;
        }
        finally
        {
            if (!committed)
            {
                for (var i = 0; i < insertedCount; i++)
                {
                    var record = inserted[i];
                    submissions.Remove((record.Request.ApplicationId, record.Request.SubmissionId));
                    invocationIds.Remove(record.InvocationId);
                }
            }
        }
    }
}
