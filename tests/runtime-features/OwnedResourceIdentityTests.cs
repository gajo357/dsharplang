using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class OwnedResourceIdentityTests
{
    private sealed record Resource(string Name);
    private static TaskCompletionSource<bool> Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task OwnedIdentityCannotOverlapAndCanBeReusedAfterSuccessfulRelease()
    {
        var shared = new Resource("shared");
        var equalButDistinct = new Resource("shared");
        Assert.Equal(shared, equalButDistinct);
        Assert.NotSame(shared, equalButDistinct);
        var releaseStarted = Signal();
        var releaseGate = Signal();
        var ownerReleases = 0;
        var duplicateReleases = 0;
        var partialReleases = 0;
        var owner = await AttemptResourceScope.CreateAsync(async (scope, ct) =>
        {
            await scope.AcquireAsync(_ => ValueTask.FromResult(shared), async _ =>
            {
                Interlocked.Increment(ref ownerReleases);
                releaseStarted.TrySetResult(true);
                await releaseGate.Task;
            }, ct);
        });
        var distinct = await AttemptResourceScope.CreateAsync(async (scope, ct) =>
            await scope.AcquireAsync(_ => ValueTask.FromResult(equalButDistinct), _ => ValueTask.CompletedTask, ct));

        async Task<AttemptResourceScope.Creation> TryDuplicate(bool acquirePartial)
        {
            return await AttemptResourceScope.CreateObservedAsync(async (scope, ct) =>
            {
                if (acquirePartial)
                    await scope.AcquireAsync(_ => ValueTask.FromResult(new Resource("partial")), _ =>
                    {
                        Interlocked.Increment(ref partialReleases);
                        return ValueTask.CompletedTask;
                    }, ct);
                await scope.AcquireAsync(_ => ValueTask.FromResult(shared), _ =>
                {
                    Interlocked.Increment(ref duplicateReleases);
                    return ValueTask.CompletedTask;
                }, ct);
            });
        }

        var duplicate = await TryDuplicate(true);
        // A baseline without the guard can return a second scope. Dispose that
        // test-only scope before the assertion so a failing control leaves no work.
        if (duplicate.Scope is not null) await duplicate.Scope.DisposeAsync();
        try
        {
            Assert.Null(duplicate.Scope);
            Assert.IsType<InvalidOperationException>(duplicate.SetupException);
            Assert.Null(duplicate.CleanupException);
            Assert.Equal(1, partialReleases);
            Assert.Equal(0, duplicateReleases);
            Assert.Equal(0, ownerReleases);

            var disposing = owner.DisposeAsync().AsTask();
            await releaseStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(disposing.IsCompleted);
            var duringCleanup = await TryDuplicate(false);
            if (duringCleanup.Scope is not null) await duringCleanup.Scope.DisposeAsync();
            Assert.Null(duringCleanup.Scope);
            Assert.IsType<InvalidOperationException>(duringCleanup.SetupException);
            Assert.Equal(0, duplicateReleases);
            releaseGate.TrySetResult(true);
            await disposing.WaitAsync(TimeSpan.FromSeconds(10));
            await owner.DisposeAsync();
            Assert.Equal(1, ownerReleases);
            await distinct.DisposeAsync();

            var reused = await AttemptResourceScope.CreateAsync(async (scope, ct) =>
                await scope.AcquireAsync(_ => ValueTask.FromResult(shared), _ => ValueTask.CompletedTask, ct));
            await reused.DisposeAsync();

            var failed = new Resource("failed");
            var releaseFault = new InvalidOperationException("controlled release failure");
            var failedOwner = await AttemptResourceScope.CreateAsync(async (scope, ct) =>
                await scope.AcquireAsync(_ => ValueTask.FromResult(failed), _ => ValueTask.FromException(releaseFault), ct));
            Assert.Same(releaseFault, await Assert.ThrowsAsync<InvalidOperationException>(() => failedOwner.DisposeAsync().AsTask()));
            Assert.Same(releaseFault, await Assert.ThrowsAsync<InvalidOperationException>(() => failedOwner.DisposeAsync().AsTask()));
            GC.KeepAlive(failed);

            var raceResource = new Resource("race");
            var arrivals = 0;
            var bothArrived = Signal();
            var proceed = Signal();
            var raceReleases = 0;
            async Task<AttemptResourceScope.Creation> Race()
            {
                return await AttemptResourceScope.CreateObservedAsync(async (scope, ct) =>
                    await scope.AcquireAsync(async _ =>
                    {
                        if (Interlocked.Increment(ref arrivals) == 2) bothArrived.TrySetResult(true);
                        await proceed.Task;
                        return raceResource;
                    }, _ => { Interlocked.Increment(ref raceReleases); return ValueTask.CompletedTask; }, ct));
            }
            var first = Race();
            var second = Race();
            await bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
            proceed.TrySetResult(true);
            var results = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));
            var winner = Assert.Single(results, item => item.Scope is not null);
            var loser = Assert.Single(results, item => item.Scope is null);
            Assert.IsType<InvalidOperationException>(loser.SetupException);
            Assert.Equal(0, raceReleases);
            await winner.Scope!.DisposeAsync();
            Assert.Equal(1, raceReleases);
        }
        finally
        {
            releaseGate.TrySetResult(true);
            await owner.DisposeAsync();
            await distinct.DisposeAsync();
        }
    }
}
