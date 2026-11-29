using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class AttemptObservationTests
{
    private sealed record BusinessResult(bool Success, string Error);
    private readonly record struct UnitLike;
    private sealed class Actor;
    private sealed class Scope(Func<ValueTask> release) : IAsyncDisposable
    {
        public int Disposals { get; private set; }
        public ValueTask DisposeAsync() { Disposals++; return release(); }
    }
    private static TaskCompletionSource<T> Signal<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static Scope ImmediateScope() => new(() => ValueTask.CompletedTask);

    [Fact]
    public async Task ObservationRetainsValuesAndIndependentPhaseExceptions()
    {
        var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
        store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var id = Guid.NewGuid();
        var request = new TargetedRequest("app", "one", TargetedOperation.Dispatch, "target", [7], [1], []);
        Assert.Equal(TargetedAcceptKind.Created, store.Accept(request, id, "worker").Kind);
        var claim = new ClaimedAttempt(store.Claim("app", "one", id, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromSeconds(30)));
        var releaseStarted = Signal<bool>(); var releaseGate = Signal<bool>(); var handleGate = Signal<BusinessResult>();
        var scope = new Scope(() => { releaseStarted.SetResult(true); return new ValueTask(releaseGate.Task); });
        var calls = 0;
        Task<AttemptObservation<BusinessResult>> Start(string implementation) =>
            claim.Observe<Scope, Actor, byte, BusinessResult>(implementation, record => Assert.Single(record.Request.Payload),
                _ => ValueTask.FromResult(scope), _ => new Actor(),
                (_, message, _) => { calls++; Assert.Equal((byte)7, message); return handleGate.Task; });
        Assert.Throws<InvalidOperationException>(() => { _ = Start("wrong"); });
        var pending = Start("worker");
        Assert.Throws<InvalidOperationException>(() => { _ = Start("worker"); });
        Assert.False(pending.IsCompleted); Assert.Equal(1, calls);
        var businessError = new BusinessResult(false, "declined");
        handleGate.SetResult(businessError);
        await releaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(pending.IsCompleted);
        releaseGate.SetResult(true);
        var observed = await pending.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(observed.HasResult); Assert.Same(businessError, observed.Result);
        Assert.Null(observed.SetupException); Assert.Null(observed.HandleException); Assert.Null(observed.CleanupException);
        Assert.Equal(1, scope.Disposals);

        var unitScope = ImmediateScope();
        var unit = await ScopedAttemptExecutor.Observe<Scope, Actor, int, UnitLike>(1,
            _ => ValueTask.FromResult(unitScope), _ => new Actor(), (_, _, _) => Task.FromResult(new UnitLike()));
        Assert.True(unit.HasResult); Assert.Equal(new UnitLike(), unit.Result); Assert.Equal(1, unitScope.Disposals);
        var nullValue = await ScopedAttemptExecutor.Observe<Scope, Actor, int, string?>(1,
            _ => ValueTask.FromResult(ImmediateScope()), _ => new Actor(), (_, _, _) => Task.FromResult<string?>(null));
        Assert.True(nullValue.HasResult); Assert.Null(nullValue.Result);

        var acquireFault = new InvalidOperationException("acquire"); var constructed = 0;
        var acquisition = await ScopedAttemptExecutor.Observe<Scope, Actor, int, int>(1,
            _ => ValueTask.FromException<Scope>(acquireFault), _ => { constructed++; return new Actor(); }, (_, _, _) => Task.FromResult(1));
        Assert.False(acquisition.HasResult); Assert.Same(acquireFault, acquisition.SetupException);
        Assert.Null(acquisition.HandleException); Assert.Null(acquisition.CleanupException); Assert.Equal(0, constructed);
        Assert.Throws<InvalidOperationException>(() => acquisition.Result);

        var factoryFault = new InvalidOperationException("factory"); var factoryScope = ImmediateScope();
        var factory = await ScopedAttemptExecutor.Observe<Scope, Actor, int, int>(1,
            _ => ValueTask.FromResult(factoryScope), _ => throw factoryFault, (_, _, _) => Task.FromResult(1));
        Assert.False(factory.HasResult); Assert.Same(factoryFault, factory.SetupException);
        Assert.Null(factory.HandleException); Assert.Null(factory.CleanupException); Assert.Equal(1, factoryScope.Disposals);

        var handleFault = new InvalidOperationException("handle"); var cleanupFault = new InvalidOperationException("cleanup");
        var factoryCleanupScope = new Scope(() => ValueTask.FromException(cleanupFault));
        var factoryAndCleanup = await ScopedAttemptExecutor.Observe<Scope, Actor, int, int>(1,
            _ => ValueTask.FromResult(factoryCleanupScope), _ => throw factoryFault, (_, _, _) => Task.FromResult(1));
        Assert.Same(factoryFault, factoryAndCleanup.SetupException); Assert.Same(cleanupFault, factoryAndCleanup.CleanupException);
        Assert.Null(factoryAndCleanup.HandleException); Assert.Equal(1, factoryCleanupScope.Disposals);
        var synchronousScope = ImmediateScope();
        var synchronous = await ScopedAttemptExecutor.Observe<Scope, Actor, int, int>(1,
            _ => ValueTask.FromResult(synchronousScope), _ => new Actor(), (_, _, _) => throw handleFault);
        Assert.Same(handleFault, synchronous.HandleException); Assert.Null(synchronous.SetupException);
        Assert.Equal(1, synchronousScope.Disposals);
        var failingScope = new Scope(() => ValueTask.FromException(cleanupFault));
        var both = await ScopedAttemptExecutor.Observe<Scope, Actor, int, int>(1,
            _ => ValueTask.FromResult(failingScope), _ => new Actor(), (_, _, _) => Task.FromException<int>(handleFault));
        Assert.False(both.HasResult); Assert.Null(both.SetupException);
        Assert.Same(handleFault, both.HandleException); Assert.Same(cleanupFault, both.CleanupException);
        Assert.Equal(1, failingScope.Disposals);

        var resultScope = new Scope(() => ValueTask.FromException(cleanupFault));
        var resultWithCleanupFailure = await ScopedAttemptExecutor.Observe<Scope, Actor, int, int>(1,
            _ => ValueTask.FromResult(resultScope), _ => new Actor(), (_, _, _) => Task.FromResult(42));
        Assert.True(resultWithCleanupFailure.HasResult); Assert.Equal(42, resultWithCleanupFailure.Result);
        Assert.Same(cleanupFault, resultWithCleanupFailure.CleanupException); Assert.Equal(1, resultScope.Disposals);

        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var cancelError = new OperationCanceledException("cancel", cancellation.Token);
        var cancelScope = ImmediateScope();
        var cancelled = await ScopedAttemptExecutor.Observe<Scope, Actor, int, int>(1,
            _ => ValueTask.FromResult(cancelScope), _ => new Actor(), (_, _, token) =>
            {
                Assert.Equal(cancellation.Token, token);
                return Task.FromException<int>(cancelError);
            }, cancellation.Token);
        Assert.False(cancelled.HasResult); Assert.Same(cancelError, cancelled.HandleException);
        Assert.Equal(cancellation.Token, ((OperationCanceledException)cancelled.HandleException!).CancellationToken);
        Assert.Equal(1, cancelScope.Disposals);
    }
}
