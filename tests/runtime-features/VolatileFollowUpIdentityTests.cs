using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class VolatileFollowUpIdentityTests
{
    private const string Application = "follow-up-identity-app";
    private const string Selected = "target-implementation";
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(1);

    [Fact]
    public void SelfIdentityRollsBackTheBatchAndAllowsADistinctRetry()
    {
        var reference = new VolatileTargetedStore(TimeSpan.FromHours(1));
        reference.InitializeClock(DateTimeOffset.UnixEpoch);
        IRuntimeStore store = reference;
        var parent = Dispatch("parent");
        var parentId = Id(1);
        var parentAttempt = Id(2);
        var parentToken = Id(3);
        var accepted = store.AcceptUnvalidated(parent, parentId, Selected);
        Assert.Equal(TargetedAcceptKind.Created, accepted.Kind);
        var claim = store.Claim(Application, parent.SubmissionId, parentId, parentAttempt, parentToken, Lease);
        Assert.Equal(AttemptTransitionStatus.Applied, claim.Status);

        var first = new TargetedFollowUp(Dispatch("first"), Id(4), Selected);
        var self = new TargetedFollowUp(Dispatch("parent"), parentId, Selected);
        var completion = new TargetedCompletion([42], [21]);
        var rejected = store.CompleteWithFollowUps(Application, parent.SubmissionId, parentId, parentAttempt, parentToken,
            completion, [first, self]);

        Assert.Equal(AttemptTransitionStatus.FollowUpIdentityCollision, rejected.Status);
        Assert.Same(claim.Ownership, rejected.Ownership);
        Assert.Same(claim.Ownership, store.GetOwnership(Application, parent.SubmissionId, parentId));
        Assert.Equal(TargetedAttemptState.Running, rejected.Ownership!.State);
        Assert.Null(rejected.Ownership.Completion);
        Assert.Same(accepted.Record, store.Lookup(Application, parent.SubmissionId));
        Assert.Equal(SubmissionProbeKind.Absent, store.ProbeTargeted(first.Request).Kind);

        var second = new TargetedFollowUp(Dispatch("second"), Id(5), Selected);
        var retried = store.CompleteWithFollowUps(Application, parent.SubmissionId, parentId, parentAttempt, parentToken,
            completion, [first, second]);

        Assert.Equal(AttemptTransitionStatus.Applied, retried.Status);
        Assert.Equal(TargetedAttemptState.Completed, retried.Ownership!.State);
        Assert.Same(completion, retried.Ownership.Completion);
        Assert.Equal(first.InvocationId, store.Lookup(Application, first.Request.SubmissionId)?.InvocationId);
        Assert.Equal(second.InvocationId, store.Lookup(Application, second.Request.SubmissionId)?.InvocationId);
        Assert.Equal(AttemptTransitionStatus.Applied,
            store.Claim(Application, second.Request.SubmissionId, second.InvocationId, Id(6), Id(7), Lease).Status);
    }

    private static TargetedRequest Dispatch(string submission) =>
        new(Application, submission, TargetedOperation.Dispatch, "target", [17], [19], []);

    private static Guid Id(int value) => new(value, 0, 0, new byte[8]);
}
