using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class VolatileCompletionFollowUpsTests
{
    private const string Application = "follow-up-app";
    private const string Parent = "parent";
    private static readonly Guid ParentId = Id(1);
    private static readonly Guid AttemptId = Id(2);
    private static readonly Guid Token = Id(3);
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(1);
    private static readonly TargetedCompletion Completion = new([42], [21]);

    [Fact]
    public void CurrentOwnerCompletesAndAcceptsClaimableFollowUps()
    {
        IRuntimeStore store = ClaimedStore();
        Assert.True(store.Capabilities.Guarantees.HasFlag(RuntimeStoreGuarantees.InProcessAtomicTargetedFollowUps));
        store.ValidateRequirements(RuntimeStoreGuarantees.InProcessAtomicTargetedFollowUps);
        Assert.Throws<NotSupportedException>(() => store.ValidateRequirements(RuntimeStoreGuarantees.AtomicCompletionFollowUps));
        Assert.Throws<NotSupportedException>(() => store.ValidateRequirements(RuntimeStoreGuarantees.Durable));

        var first = FollowUp("first", 10);
        var second = FollowUp("second", 11);
        var result = store.CompleteWithFollowUps(Application, Parent, ParentId, AttemptId, Token, Completion, [first, second]);

        Assert.Equal(AttemptTransitionStatus.Applied, result.Status);
        var parent = ParentOwnership(store);
        Assert.Equal(TargetedAttemptState.Completed, parent.State);
        Assert.Same(parent, result.Ownership);
        Assert.Equal(new byte[] { 42 }, parent.Completion!.Payload);
        Assert.Equal(new byte[] { 21 }, parent.Completion.ContractMetadata);
        Assert.Equal(CancellationRequestStatus.AlreadyTerminal, store.RequestCancellation(Application, Parent, ParentId).Status);

        foreach (var followUp in new[] { first, second })
        {
            var record = store.Lookup(Application, followUp.Request.SubmissionId);
            Assert.NotNull(record);
            Assert.Equal(followUp.InvocationId, record.InvocationId);
            Assert.Equal(followUp.SelectedImplementation, record.SelectedImplementation);
            Assert.Same(followUp.Request, record.Request);
            Assert.Equal(TargetedAttemptState.Eligible, store.GetOwnership(Application, followUp.Request.SubmissionId, record.InvocationId)!.State);
        }
        Assert.Equal(AttemptTransitionStatus.Applied, store.Claim(Application, "first", first.InvocationId, Id(12), Id(13), Lease).Status);

        var repeated = store.CompleteWithFollowUps(Application, Parent, ParentId, AttemptId, Token, Completion,
            [first, second, FollowUp("uncommitted", 14)]);
        Assert.Equal(AttemptTransitionStatus.NotEligible, repeated.Status);
        Assert.Same(parent, ParentOwnership(store));
        Assert.Null(store.Lookup(Application, "uncommitted"));
    }

    [Fact]
    public void ExactRetainedIdentityIsReusedWithoutReplacingItsAttempt()
    {
        IRuntimeStore store = ClaimedStore();
        var retained = FollowUp("retained", 10);
        var original = store.AcceptUnvalidated(retained.Request, retained.InvocationId, retained.SelectedImplementation).Record;
        var claim = store.Claim(Application, "retained", retained.InvocationId, Id(11), Id(12), Lease);
        Assert.Equal(AttemptTransitionStatus.Applied, claim.Status);

        var equivalent = FollowUp("retained", 10);
        Assert.Equal(AttemptTransitionStatus.Applied, store.CompleteWithFollowUps(Application, Parent, ParentId, AttemptId,
            Token, Completion, [equivalent, FollowUp("new", 13)]).Status);

        Assert.Same(original, store.Lookup(Application, "retained"));
        Assert.Same(claim.Ownership, store.GetOwnership(Application, "retained", retained.InvocationId));
        Assert.NotNull(store.Lookup(Application, "new"));
    }

    [Theory]
    [InlineData("publication")]
    [InlineData("request")]
    [InlineData("selection")]
    [InlineData("changed identity")]
    [InlineData("existing invocation")]
    [InlineData("existing attempt")]
    [InlineData("repeated batch identity")]
    public void RejectionOfSecondFollowUpRollsBackFirstAdmission(string conflict)
    {
        IRuntimeStore store = ClaimedStore();
        var retained = FollowUp("retained", 10);
        var existing = store.AcceptUnvalidated(retained.Request, retained.InvocationId, retained.SelectedImplementation).Record;
        var publication = store.AcceptPublication(new PublicationRequest(Application, "publication", [], [1], []), Id(15), []).Record;
        var first = FollowUp("first", 11);
        var second = conflict switch
        {
            "publication" => FollowUp("publication", 12),
            "request" => retained with { Request = Message("retained", payload: [99]) },
            "selection" => retained with { SelectedImplementation = "different" },
            "changed identity" => retained with { InvocationId = Id(12) },
            "existing invocation" => FollowUp("second", 10),
            "existing attempt" => FollowUp("second", 2),
            "repeated batch identity" => FollowUp("second", 11),
            _ => throw new ArgumentOutOfRangeException(nameof(conflict))
        };
        var expected = conflict is "existing invocation" or "existing attempt" or "repeated batch identity"
            ? AttemptTransitionStatus.FollowUpIdentityCollision
            : AttemptTransitionStatus.FollowUpConflict;
        var parent = ParentOwnership(store);

        var rejected = store.CompleteWithFollowUps(Application, Parent, ParentId, AttemptId, Token, Completion, [first, second]);
        Assert.Equal(expected, rejected.Status);
        Assert.Same(parent, rejected.Ownership);
        Assert.Same(parent, ParentOwnership(store));
        Assert.Equal(TargetedAttemptState.Running, parent.State);
        Assert.Null(parent.Completion);
        Assert.Null(store.Lookup(Application, "first"));
        Assert.Null(store.Lookup(Application, "second"));
        Assert.Same(existing, store.Lookup(Application, "retained"));
        Assert.Same(publication, store.LookupPublication(Application, "publication"));

        var retry = store.CompleteWithFollowUps(Application, Parent, ParentId, AttemptId, Token, Completion,
            [first, FollowUp("second", 12)]);
        Assert.Equal(AttemptTransitionStatus.Applied, retry.Status);
        Assert.Equal(first.InvocationId, store.Lookup(Application, "first")!.InvocationId);
        Assert.Equal(Id(12), store.Lookup(Application, "second")!.InvocationId);
    }

    [Fact]
    public void RejectsIneligibleInputsWithoutCompletingOrAdmitting()
    {
        IRuntimeStore store = ClaimedStore();
        var valid = FollowUp("valid", 10);
        TargetedFollowUp[] ineligible =
        [
            FollowUp("invalid", 11) with { Request = Message("invalid", "other-app") },
            FollowUp("invalid", 11) with { Request = Message("invalid", operation: TargetedOperation.Invoke) },
            FollowUp("invalid", 11) with { InvocationId = Guid.Empty },
            FollowUp("invalid", 11) with { SelectedImplementation = " " },
            null!
        ];
        var parent = ParentOwnership(store);

        Assert.Throws<ArgumentException>(() => store.CompleteWithFollowUps(Application, Parent, ParentId, AttemptId, Token, Completion, []));
        foreach (var invalid in ineligible)
        {
            Assert.Throws<ArgumentException>(() =>
                store.CompleteWithFollowUps(Application, Parent, ParentId, AttemptId, Token, Completion, [valid, invalid]));
            Assert.Same(parent, ParentOwnership(store));
            Assert.Null(store.Lookup(Application, "valid"));
            Assert.Null(store.Lookup(Application, "invalid"));
            Assert.Null(store.Lookup("other-app", "invalid"));
        }
    }

    [Fact]
    public void ExactLeaseExpiryAndTakeoverRejectStaleFollowUps()
    {
        var backing = ClaimedStore();
        IRuntimeStore store = backing;
        var deadline = ParentOwnership(store).LeaseUntil!.Value;
        var stale = FollowUp("stale", 10);
        backing.AdvanceClock(deadline);
        Assert.Equal(AttemptTransitionStatus.Expired, store.CompleteWithFollowUps(Application, Parent, ParentId,
            AttemptId, Token, Completion, [stale]).Status);
        Assert.Null(store.Lookup(Application, "stale"));

        Assert.Equal(AttemptTransitionStatus.Applied, store.RecoverExpiredAsRetry(Application, Parent, ParentId,
            AttemptId, Token, deadline, TimeSpan.Zero).Status);
        var replacement = store.Claim(Application, Parent, ParentId, Id(4), Id(5), Lease);
        Assert.Equal(AttemptTransitionStatus.Applied, replacement.Status);
        Assert.Equal(AttemptTransitionStatus.InvalidOwner, store.CompleteWithFollowUps(Application, Parent, ParentId,
            AttemptId, Token, Completion, [stale]).Status);
        Assert.Same(replacement.Ownership, ParentOwnership(store));
        Assert.Null(store.Lookup(Application, "stale"));

        Assert.Equal(AttemptTransitionStatus.Applied, store.CompleteWithFollowUps(Application, Parent, ParentId,
            Id(4), Id(5), Completion, [FollowUp("current", 10)]).Status);
        Assert.Equal(Id(4), ParentOwnership(store).AttemptId);
        Assert.Equal(Id(10), store.Lookup(Application, "current")!.InvocationId);
    }

    [Fact]
    public void CancellationRetainsTheObservedExitWithoutPublishingFollowUps()
    {
        IRuntimeStore store = ClaimedStore();
        Assert.Equal(CancellationRequestStatus.Applied, store.RequestCancellation(Application, Parent, ParentId).Status);

        var result = store.CompleteWithFollowUps(Application, Parent, ParentId, AttemptId, Token, Completion, [FollowUp("cancelled", 10)]);

        Assert.Equal(AttemptTransitionStatus.CancellationFinalized, result.Status);
        var parent = ParentOwnership(store);
        Assert.Equal(TargetedAttemptState.Cancelled, parent.State);
        Assert.Null(parent.Completion);
        Assert.Same(Completion, parent.ObservedCancellationExit!.Completion);
        Assert.Null(store.Lookup(Application, "cancelled"));
        Assert.Equal(TargetedAcceptKind.Created, store.AcceptUnvalidated(Message("unrelated"), Id(10), "selection").Kind);
    }

    [Fact]
    public async Task ConcurrentCompletionsAdmitOnlyTheWinningBatch()
    {
        IRuntimeStore store = ClaimedStore();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = Commit("first", 10);
        var second = Commit("second", 20);
        start.SetResult();
        var results = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Single(results, result => result.Status == AttemptTransitionStatus.Applied);
        Assert.Single(results, result => result.Status == AttemptTransitionStatus.NotEligible);
        var winningPrefix = results[0].Status == AttemptTransitionStatus.Applied ? "first" : "second";
        var losingPrefix = results[0].Status == AttemptTransitionStatus.Applied ? "second" : "first";
        Assert.Same(results[0].Ownership, results[1].Ownership);
        Assert.Equal(TargetedAttemptState.Completed, ParentOwnership(store).State);
        Assert.NotNull(store.Lookup(Application, $"{winningPrefix}-1"));
        Assert.NotNull(store.Lookup(Application, $"{winningPrefix}-2"));
        Assert.Null(store.Lookup(Application, $"{losingPrefix}-1"));
        Assert.Null(store.Lookup(Application, $"{losingPrefix}-2"));

        async Task<AttemptTransitionResult> Commit(string prefix, int id)
        {
            await start.Task;
            return store.CompleteWithFollowUps(Application, Parent, ParentId, AttemptId, Token, Completion,
                [FollowUp($"{prefix}-1", id), FollowUp($"{prefix}-2", id + 1)]);
        }
    }

    private static VolatileTargetedStore ClaimedStore()
    {
        var store = new VolatileTargetedStore(Lease);
        store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(TargetedAcceptKind.Created, store.Accept(Message(Parent, operation: TargetedOperation.Invoke), ParentId, "parent-selection").Kind);
        Assert.Equal(AttemptTransitionStatus.Applied, store.Claim(Application, Parent, ParentId, AttemptId, Token, Lease).Status);
        return store;
    }

    private static TargetedOwnership ParentOwnership(IRuntimeStore store) => store.GetOwnership(Application, Parent, ParentId)!;

    private static TargetedFollowUp FollowUp(string key, int identity) => new(Message(key), Id(identity), "selection");

    private static TargetedRequest Message(string key, string application = Application,
        TargetedOperation operation = TargetedOperation.Dispatch, byte[]? payload = null) =>
        new(application, key, operation, "target", payload ?? [1], [2], []);

    private static Guid Id(int value) => new(value, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
}
