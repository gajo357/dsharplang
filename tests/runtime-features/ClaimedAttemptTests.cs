using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ClaimedAttemptTests
{
    private sealed class Scope : IAsyncDisposable
    {
        public int Disposals { get; private set; }
        public ValueTask DisposeAsync() { Disposals++; return ValueTask.CompletedTask; }
    }
    private sealed record Actor(Scope Scope);
    private static TaskCompletionSource<T> Signal<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static AttemptTransitionResult Claim(VolatileTargetedStore store, string submission, string selection, byte payload)
    {
        var request = new TargetedRequest("app", submission, TargetedOperation.Dispatch, "target", [payload], [1], []);
        var id = Guid.NewGuid();
        Assert.Equal(TargetedAcceptKind.Created, store.Accept(request, id, selection).Kind);
        return store.Claim("app", submission, id, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task ClaimedSelectionIsExactSingleUseAndIsolated()
    {
        var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
        store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var claimA = Claim(store, "a", "selected-A", 11);
        var claimB = Claim(store, "b", "selected-B", 22);
        Assert.Equal(AttemptTransitionStatus.Applied, claimA.Status);
        Assert.Equal(AttemptTransitionStatus.Applied, claimB.Status);
        Assert.Throws<ArgumentException>(() => new ClaimedAttempt(new(AttemptTransitionStatus.NotEligible, claimA.Ownership)));
        Assert.Throws<ArgumentException>(() => new ClaimedAttempt(new(AttemptTransitionStatus.Applied, claimA.Ownership! with { Token = null })));
        Assert.Throws<ArgumentException>(() => new ClaimedAttempt(new(AttemptTransitionStatus.Applied, claimA.Ownership! with { State = TargetedAttemptState.Eligible })));

        var first = new ClaimedAttempt(claimA);
        var second = new ClaimedAttempt(claimB);
        var scopeA = new Scope();
        var scopeB = new Scope();
        var pendingA = Signal<int>();
        var pendingB = Signal<int>();
        var decoded = new List<(Guid Id, string Selected, byte Message)>();
        var handled = new List<(Actor Actor, byte Message)>();
        var acquired = 0;
        byte Decode(TargetedRecord record)
        {
            var message = Assert.Single(record.Request.Payload);
            decoded.Add((record.InvocationId, record.SelectedImplementation, message));
            return message;
        }
        Task<int> Run(ClaimedAttempt attempt, string selected, Scope scope, Task<int> result) =>
            attempt.Run<Scope, Actor, byte, int>(selected, Decode,
                _ => { acquired++; return ValueTask.FromResult(scope); },
                value => new Actor(value), (actor, message, _) => { handled.Add((actor, message)); return result; });

        Assert.Throws<InvalidOperationException>(() => { _ = Run(first, "selected-a", scopeA, pendingA.Task); });
        Assert.Empty(decoded);
        Assert.Equal(0, acquired);
        var resultA = Run(first, "selected-A", scopeA, pendingA.Task);
        var resultB = Run(second, "selected-B", scopeB, pendingB.Task);
        Assert.False(resultA.IsCompleted);
        Assert.False(resultB.IsCompleted);
        Assert.Equal(new[] { claimA.Ownership!.Invocation.InvocationId, claimB.Ownership!.Invocation.InvocationId }, decoded.Select(x => x.Id));
        Assert.Equal(new[] { "selected-A", "selected-B" }, decoded.Select(x => x.Selected));
        Assert.Equal(new byte[] { 11, 22 }, handled.Select(x => x.Message));
        Assert.NotSame(handled[0].Actor, handled[1].Actor);
        Assert.Same(scopeA, handled[0].Actor.Scope);
        Assert.Same(scopeB, handled[1].Actor.Scope);
        Assert.Throws<InvalidOperationException>(() => { _ = Run(first, "selected-A", scopeA, pendingA.Task); });
        Assert.Equal(2, acquired);
        Assert.Equal(2, decoded.Count);
        Assert.Equal(2, handled.Count);
        pendingB.SetResult(220);
        Assert.Equal(220, await resultB.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.False(resultA.IsCompleted);
        Assert.Equal(1, scopeB.Disposals);
        pendingA.SetResult(110);
        Assert.Equal(110, await resultA.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, scopeA.Disposals);

        var failed = new ClaimedAttempt(Claim(store, "bad", "selected-C", 3));
        var decodeFault = new InvalidOperationException("decode");
        Assert.Same(decodeFault, Assert.Throws<InvalidOperationException>(() =>
        {
            _ = failed.Run<Scope, Actor, byte, int>("selected-C", _ => throw decodeFault,
                _ => { acquired++; return ValueTask.FromResult(new Scope()); }, s => new Actor(s), (_, _, _) => Task.FromResult(1));
        }));
        Assert.Throws<InvalidOperationException>(() => { _ = Run(failed, "selected-C", new Scope(), Task.FromResult(1)); });
        Assert.Equal(2, acquired);

        var raced = new ClaimedAttempt(Claim(store, "race", "selected-D", 4));
        var gate = Signal<bool>();
        var raceResult = Signal<int>();
        var raceScope = new Scope();
        var decodes = 0;
        var handlers = 0;
        async Task<(bool Started, Task<int>? Result)> Race()
        {
            await gate.Task;
            try
            {
                var task = raced.Run<Scope, Actor, byte, int>("selected-D",
                    record => { Interlocked.Increment(ref decodes); return Assert.Single(record.Request.Payload); },
                    _ => ValueTask.FromResult(raceScope), s => new Actor(s),
                    (_, _, _) => { Interlocked.Increment(ref handlers); return raceResult.Task; });
                return (true, task);
            }
            catch (InvalidOperationException) { return (false, null); }
        }
        var racers = new[] { Task.Run(Race), Task.Run(Race) };
        gate.SetResult(true);
        var outcomes = await Task.WhenAll(racers).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Single(outcomes, item => item.Started);
        Assert.Single(outcomes, item => !item.Started);
        Assert.Equal(1, decodes);
        Assert.Equal(1, handlers);
        raceResult.SetResult(44);
        Assert.Equal(44, await outcomes.Single(item => item.Started).Result!.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, raceScope.Disposals);
    }
}
