using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ScopedAttemptExecutorTests
{
    private sealed record BusinessResult(bool Success, string Error);
    private readonly record struct UnitLike;
    private sealed record Actor(Scope Scope);

    private sealed class Scope(Func<ValueTask> release) : IAsyncDisposable
    {
        public int Disposals { get; private set; }
        public ValueTask DisposeAsync()
        {
            Disposals++;
            return release();
        }
    }

    private static Scope ImmediateScope() => new(() => ValueTask.CompletedTask);
    private static TaskCompletionSource<T> Signal<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task SelectedAttemptsIsolateResultsAndAlwaysReleaseAcquiredScopes()
    {
        var firstReleaseStarted = Signal<bool>();
        var secondReleaseStarted = Signal<bool>();
        var firstRelease = Signal<bool>();
        var secondRelease = Signal<bool>();
        var firstScope = new Scope(() => { firstReleaseStarted.SetResult(true); return new ValueTask(firstRelease.Task); });
        var secondScope = new Scope(() => { secondReleaseStarted.SetResult(true); return new ValueTask(secondRelease.Task); });
        var firstResult = Signal<int>();
        var secondResult = Signal<int>();
        var actors = new List<Actor>();
        var calls = new List<(Actor Actor, int Message, CancellationToken Token)>();
        using var cancellation = new CancellationTokenSource();

        Task<int> Start(Scope scope, int message, Task<int> result) =>
            ScopedAttemptExecutor.Run<Scope, Actor, int, int>(message,
                token => { Assert.Equal(cancellation.Token, token); return ValueTask.FromResult(scope); },
                acquired => { var actor = new Actor(acquired); actors.Add(actor); return actor; },
                (actor, value, token) => { calls.Add((actor, value, token)); return result; }, cancellation.Token);

        var first = Start(firstScope, 11, firstResult.Task);
        var second = Start(secondScope, 22, secondResult.Task);
        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);
        Assert.Equal(2, actors.Count);
        Assert.NotSame(actors[0], actors[1]);
        Assert.Same(firstScope, actors[0].Scope);
        Assert.Same(secondScope, actors[1].Scope);
        Assert.Equal(new[] { 11, 22 }, calls.Select(call => call.Message));
        Assert.Same(actors[0], calls[0].Actor);
        Assert.Same(actors[1], calls[1].Actor);
        Assert.All(calls, call => Assert.Equal(cancellation.Token, call.Token));

        var originalFault = new InvalidOperationException("selected attempt failed");
        secondResult.SetException(originalFault);
        await secondReleaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(second.IsCompleted);
        Assert.False(first.IsCompleted);
        secondRelease.SetResult(true);
        Assert.Same(originalFault, await Assert.ThrowsAsync<InvalidOperationException>(() => second));
        Assert.Equal(1, secondScope.Disposals);
        Assert.False(first.IsCompleted);
        firstResult.SetResult(37);
        await firstReleaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(first.IsCompleted);
        firstRelease.SetResult(true);
        Assert.Equal(37, await first.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, firstScope.Disposals);
        Assert.Equal(2, calls.Count);

        var acquisitionGate = Signal<Scope>();
        var delayedScope = ImmediateScope();
        var delayedFactories = 0;
        var delayed = ScopedAttemptExecutor.Run<Scope, Actor, int, int>(5,
            _ => new ValueTask<Scope>(acquisitionGate.Task),
            scope => { delayedFactories++; return new Actor(scope); }, (_, value, _) => Task.FromResult(value));
        Assert.False(delayed.IsCompleted);
        Assert.Equal(0, delayedFactories);
        acquisitionGate.SetResult(delayedScope);
        Assert.Equal(5, await delayed.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, delayedFactories);
        Assert.Equal(1, delayedScope.Disposals);

        var business = new BusinessResult(false, "declined");
        var businessScope = ImmediateScope();
        var observed = await ScopedAttemptExecutor.Run<Scope, Actor, int, BusinessResult>(1,
            _ => ValueTask.FromResult(businessScope), scope => new Actor(scope),
            (_, _, _) => Task.FromResult(business));
        Assert.Same(business, observed);
        Assert.Equal(1, businessScope.Disposals);
        var unitScope = ImmediateScope();
        Assert.Equal(new UnitLike(), await ScopedAttemptExecutor.Run<Scope, Actor, int, UnitLike>(1,
            _ => ValueTask.FromResult(unitScope), scope => new Actor(scope),
            (_, _, _) => Task.FromResult(new UnitLike())));
        Assert.Equal(1, unitScope.Disposals);

        var acquisitionFault = new InvalidOperationException("acquisition");
        Scope? unreturnedScope = null;
        var constructed = 0;
        var acquisition = ScopedAttemptExecutor.Run<Scope, Actor, int, int>(1,
            _ => { unreturnedScope = ImmediateScope(); return ValueTask.FromException<Scope>(acquisitionFault); },
            scope => { constructed++; return new Actor(scope); }, (_, _, _) => Task.FromResult(1));
        Assert.Same(acquisitionFault, await Assert.ThrowsAsync<InvalidOperationException>(() => acquisition));
        Assert.Equal(0, constructed);
        Assert.NotNull(unreturnedScope);
        Assert.Equal(0, unreturnedScope.Disposals);

        var factoryFault = new InvalidOperationException("factory");
        var factoryScope = ImmediateScope();
        var factory = ScopedAttemptExecutor.Run<Scope, Actor, int, int>(1,
            _ => ValueTask.FromResult(factoryScope), _ => throw factoryFault, (_, _, _) => Task.FromResult(1));
        Assert.Same(factoryFault, await Assert.ThrowsAsync<InvalidOperationException>(() => factory));
        Assert.Equal(1, factoryScope.Disposals);

        var synchronousFault = new InvalidOperationException("synchronous Handle");
        var faultScope = ImmediateScope();
        var faulted = ScopedAttemptExecutor.Run<Scope, Actor, int, int>(1,
            _ => ValueTask.FromResult(faultScope), scope => new Actor(scope), (_, _, _) => throw synchronousFault);
        Assert.Same(synchronousFault, await Assert.ThrowsAsync<InvalidOperationException>(() => faulted));
        Assert.Equal(1, faultScope.Disposals);

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var cancelScope = ImmediateScope();
        var cancelledAttempt = ScopedAttemptExecutor.Run<Scope, Actor, int, int>(1,
            _ => ValueTask.FromResult(cancelScope), scope => new Actor(scope),
            (_, _, token) => { Assert.Equal(cancelled.Token, token); return Task.FromCanceled<int>(token); }, cancelled.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledAttempt);
        Assert.Equal(1, cancelScope.Disposals);

        var cleanupFault = new InvalidOperationException("cleanup");
        var cleanupScope = new Scope(() => ValueTask.FromException(cleanupFault));
        var cleanup = ScopedAttemptExecutor.Run<Scope, Actor, int, int>(1,
            _ => ValueTask.FromResult(cleanupScope), scope => new Actor(scope), (_, _, _) => throw synchronousFault);
        Assert.Same(cleanupFault, await Assert.ThrowsAsync<InvalidOperationException>(() => cleanup));
        Assert.Equal(1, cleanupScope.Disposals);
        var successCleanupScope = new Scope(() => ValueTask.FromException(cleanupFault));
        var failedCleanupAfterSuccess = ScopedAttemptExecutor.Run<Scope, Actor, int, int>(1,
            _ => ValueTask.FromResult(successCleanupScope), scope => new Actor(scope), (_, _, _) => Task.FromResult(99));
        Assert.Same(cleanupFault, await Assert.ThrowsAsync<InvalidOperationException>(() => failedCleanupAfterSuccess));
        Assert.Equal(1, successCleanupScope.Disposals);
    }
}
