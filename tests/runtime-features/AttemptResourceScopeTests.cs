using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class AttemptResourceScopeTests
{
    private sealed record Resource(string Name);
    private sealed record Actor(Resource First, Resource Second);
    private static TaskCompletionSource<T> Signal<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task AcquiredResourcesAreOwnedUntilSharedCleanupCompletes()
    {
        var first = new Resource("first"); var second = new Resource("second");
        var releaseStarted = Signal<bool>(); var releaseGate = Signal<bool>();
        var handleGate = Signal<int>(); var order = new List<string>();
        AttemptResourceScope? captured = null;
        var actorCalls = 0; var handleCalls = 0;
        var result = ScopedAttemptExecutor.Run<AttemptResourceScope, Actor, int, int>(7,
            token => AttemptResourceScope.CreateAsync(async (scope, ct) =>
            {
                captured = scope;
                await scope.AcquireAsync(_ => ValueTask.FromResult(first), value => { order.Add(value.Name); return ValueTask.CompletedTask; }, ct);
                await scope.AcquireAsync(_ => ValueTask.FromResult(second), value =>
                {
                    order.Add(value.Name); releaseStarted.SetResult(true); return new ValueTask(releaseGate.Task);
                }, ct);
            }, token),
            _ => { actorCalls++; return new Actor(first, second); },
            (actor, message, _) =>
            {
                handleCalls++; Assert.Same(first, actor.First); Assert.Same(second, actor.Second); Assert.Equal(7, message);
                return handleGate.Task;
            });
        Assert.False(result.IsCompleted);
        Assert.Equal(1, actorCalls); Assert.Equal(1, handleCalls); Assert.Empty(order);
        Assert.NotNull(captured);
        var lateFactoryCalls = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await captured.AcquireAsync(_ => { lateFactoryCalls++; return ValueTask.FromResult(new Resource("late")); }, _ => ValueTask.CompletedTask));
        Assert.Equal(0, lateFactoryCalls);
        handleGate.SetResult(42);
        await releaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(result.IsCompleted);
        var anotherDispose = captured.DisposeAsync().AsTask();
        Assert.False(anotherDispose.IsCompleted);
        Assert.Equal(new[] { "second" }, order);
        releaseGate.SetResult(true);
        Assert.Equal(42, await result.WaitAsync(TimeSpan.FromSeconds(10)));
        await anotherDispose.WaitAsync(TimeSpan.FromSeconds(10));
        await captured.DisposeAsync();
        Assert.Equal(new[] { "second", "first" }, order);

        var setupFault = new InvalidOperationException("acquire failed");
        var releasedPartial = 0; var neverConstructed = 0;
        var failedSetup = ScopedAttemptExecutor.Run<AttemptResourceScope, Actor, int, int>(1,
            token => AttemptResourceScope.CreateAsync(async (scope, ct) =>
            {
                await scope.AcquireAsync(_ => ValueTask.FromResult(first), _ => { releasedPartial++; return ValueTask.CompletedTask; }, ct);
                await scope.AcquireAsync<Resource>(_ => ValueTask.FromException<Resource>(setupFault), _ => ValueTask.CompletedTask, ct);
            }, token),
            _ => { neverConstructed++; return new Actor(first, second); }, (_, _, _) => Task.FromResult(1));
        Assert.Same(setupFault, await Assert.ThrowsAsync<InvalidOperationException>(() => failedSetup));
        Assert.Equal(1, releasedPartial); Assert.Equal(0, neverConstructed);

        using var cancellation = new CancellationTokenSource();
        var releasedOnCancel = 0;
        var cancelled = AttemptResourceScope.CreateAsync(async (scope, ct) =>
        {
            await scope.AcquireAsync(_ => ValueTask.FromResult(first), _ => { releasedOnCancel++; return ValueTask.CompletedTask; }, ct);
            cancellation.Cancel();
            await scope.AcquireAsync<Resource>(token => ValueTask.FromCanceled<Resource>(token), _ => ValueTask.CompletedTask, ct);
        }, cancellation.Token).AsTask();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        Assert.Equal(1, releasedOnCancel);

        var duplicateReleases = 0;
        var duplicate = AttemptResourceScope.CreateAsync(async (scope, ct) =>
        {
            await scope.AcquireAsync(_ => ValueTask.FromResult(first), _ => { duplicateReleases++; return ValueTask.CompletedTask; }, ct);
            await scope.AcquireAsync(_ => ValueTask.FromResult(first), _ => { duplicateReleases++; return ValueTask.CompletedTask; }, ct);
        }).AsTask();
        await Assert.ThrowsAsync<InvalidOperationException>(() => duplicate);
        Assert.Equal(1, duplicateReleases);

        var faultedReleaseOrder = new List<string>();
        var one = new InvalidOperationException("one"); var two = new InvalidOperationException("two");
        var scopeWithFailures = await AttemptResourceScope.CreateAsync(async (scope, ct) =>
        {
            await scope.AcquireAsync(_ => ValueTask.FromResult(first), value => { faultedReleaseOrder.Add(value.Name); return ValueTask.FromException(one); }, ct);
            await scope.AcquireAsync(_ => ValueTask.FromResult(second), value => { faultedReleaseOrder.Add(value.Name); return ValueTask.FromException(two); }, ct);
        });
        var releaseError = await Assert.ThrowsAsync<AggregateException>(() => scopeWithFailures.DisposeAsync().AsTask());
        Assert.Equal(new[] { "second", "first" }, faultedReleaseOrder);
        Assert.Same(two, releaseError.InnerExceptions[0]); Assert.Same(one, releaseError.InnerExceptions[1]);
        Assert.Same(releaseError, await Assert.ThrowsAsync<AggregateException>(() => scopeWithFailures.DisposeAsync().AsTask()));
        Assert.Equal(2, faultedReleaseOrder.Count);

        var handlerFault = new InvalidOperationException("handle failed");
        var releasedAfterFault = 0;
        var faultedHandle = ScopedAttemptExecutor.Run<AttemptResourceScope, Actor, int, int>(1,
            token => AttemptResourceScope.CreateAsync(async (scope, ct) =>
                { await scope.AcquireAsync(_ => ValueTask.FromResult(first), _ => { releasedAfterFault++; return ValueTask.CompletedTask; }, ct); }, token),
            _ => new Actor(first, second), (_, _, _) => Task.FromException<int>(handlerFault));
        Assert.Same(handlerFault, await Assert.ThrowsAsync<InvalidOperationException>(() => faultedHandle));
        Assert.Equal(1, releasedAfterFault);
    }
}
