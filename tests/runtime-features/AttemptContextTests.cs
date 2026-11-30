using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class AttemptContextTests
{
    private sealed record Actor(AttemptInvocationContext Context);
    private sealed class Resource;
    private static TaskCompletionSource<T> Signal<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task DistinctClaimsForwardTheirOwnContexts()
    {
        var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
        store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        (ClaimedAttempt Claim, Guid Invocation, Guid Attempt) Make(string app, string parent, byte value)
        {
            var id = Guid.NewGuid(); var attempt = Guid.NewGuid();
            var request = new TargetedRequest(app, "one", TargetedOperation.Invoke, "public-target", [value], [1], [], parent, parent + "-attempt");
            Assert.Equal(TargetedAcceptKind.Created, store.Accept(request, id, "selected").Kind);
            return (new ClaimedAttempt(store.Claim(app, "one", id, attempt, Guid.NewGuid(), TimeSpan.FromSeconds(30))), id, attempt);
        }
        var first = Make("app-a", "parent-a", 7); var second = Make("app-b", "parent-b", 9);
        var calls = 0; var contexts = new List<AttemptInvocationContext>();
        var gateA = Signal<int>(); var gateB = Signal<int>();
        var releaseA = Signal<bool>(); var releaseB = Signal<bool>();
        var startedA = Signal<bool>(); var startedB = Signal<bool>();
        Task<AttemptObservation<int>> Start(ClaimedAttempt claim, string implementation, TaskCompletionSource<int> gate,
            TaskCompletionSource<bool> started, TaskCompletionSource<bool> release) =>
            claim.ObserveOwnedWithContext<Actor, byte, int>(implementation,
                record => Assert.Single(record.Request.Payload),
                async (context, scope, token) =>
                {
                    contexts.Add(context);
                    await scope.AcquireAsync(_ => ValueTask.FromResult(new Resource()),
                        async _ => { started.SetResult(true); await release.Task; }, token);
                },
                (context, _) => { Assert.Same(contexts[^1], context); return new Actor(context); },
                (actor, message, _) =>
                {
                    calls++;
                    Assert.Equal(message == 7 ? "app-a" : "app-b", actor.Context.ApplicationId);
                    return gate.Task;
                });
        Assert.Throws<InvalidOperationException>(() => { _ = Start(first.Claim, "other", gateA, startedA, releaseA); });
        Assert.Empty(contexts); Assert.Equal(0, calls);
        var a = Start(first.Claim, "selected", gateA, startedA, releaseA);
        var b = Start(second.Claim, "selected", gateB, startedB, releaseB);
        Assert.Throws<InvalidOperationException>(() => { _ = Start(first.Claim, "selected", gateA, startedA, releaseA); });
        Assert.Equal(2, calls); Assert.Equal(2, contexts.Count); Assert.NotSame(contexts[0], contexts[1]);
        Assert.Equal(("app-a", first.Invocation, first.Attempt, "public-target", "selected", "parent-a", "parent-a-attempt"),
            (contexts[0].ApplicationId, contexts[0].InvocationId, contexts[0].AttemptId, contexts[0].RequestedTarget,
             contexts[0].SelectedImplementation, contexts[0].ParentInvocationId, contexts[0].ParentAttemptId));
        Assert.Equal(("app-b", second.Invocation, second.Attempt, "public-target", "selected", "parent-b", "parent-b-attempt"),
            (contexts[1].ApplicationId, contexts[1].InvocationId, contexts[1].AttemptId, contexts[1].RequestedTarget,
             contexts[1].SelectedImplementation, contexts[1].ParentInvocationId, contexts[1].ParentAttemptId));
        Assert.False(a.IsCompleted); Assert.False(b.IsCompleted);
        gateA.SetResult(17); await startedA.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(a.IsCompleted); Assert.False(b.IsCompleted); releaseA.SetResult(true);
        var resultA = await a.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(resultA.HasResult); Assert.Equal(17, resultA.Result); Assert.Null(resultA.CleanupException);
        gateB.SetResult(29); await startedB.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(b.IsCompleted); releaseB.SetResult(true);
        var resultB = await b.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(resultB.HasResult); Assert.Equal(29, resultB.Result); Assert.Null(resultB.CleanupException);
    }
}
