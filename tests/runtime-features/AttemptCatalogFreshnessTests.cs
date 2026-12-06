using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class AttemptCatalogFreshnessTests
{
    private sealed class Actor { }
    private sealed class Lease { }
    private static TaskCompletionSource<bool> Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task CatalogRejectsRepeatedActorAcrossRecipesAndAwaitsCleanup()
    {
        var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
        store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        ClaimedAttempt Claim(string name, string selection)
        {
            var id = Guid.NewGuid();
            var request = new TargetedRequest("app", name, TargetedOperation.Dispatch, "target", [1], [1], []);
            Assert.Equal(TargetedAcceptKind.Created, store.Accept(request, id, selection).Kind);
            return new ClaimedAttempt(store.Claim("app", name, id, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromSeconds(30)));
        }

        var shared = new Actor();
        var started = Gate();
        var finish = Gate();
        var cleanupStarted = Gate();
        var finishCleanup = Gate();
        var calls = 0;
        var releases = 0;
        AttemptExecutionRecipe<int> Recipe(string id, Func<Actor> factory, bool suspendHandle, bool suspendCleanup) =>
            AttemptExecutionRecipe<int>.Create<Actor, byte>(id, record => Assert.Single(record.Request.Payload),
                async (_, scope, token) => await scope.AcquireAsync(_ => ValueTask.FromResult(new Lease()), _ =>
                {
                    Interlocked.Increment(ref releases);
                    if (!suspendCleanup) return ValueTask.CompletedTask;
                    cleanupStarted.TrySetResult(true);
                    return new ValueTask(finishCleanup.Task);
                }, token),
                (_, _) => factory(),
                async (_, _, _) =>
                {
                    Interlocked.Increment(ref calls);
                    if (suspendHandle) { started.TrySetResult(true); await finish.Task; }
                    return 7;
                });
        var catalog = new AttemptExecutionCatalog<int>([
            Recipe("first", () => shared, true, false),
            Recipe("second", () => shared, false, true),
            Recipe("fresh", () => new Actor(), false, false)
        ]);

        var first = catalog.Observe(Claim("one", "first"));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var duplicate = catalog.Observe(Claim("two", "second"));
        await cleanupStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(duplicate.IsCompleted);
        Assert.Equal(1, Volatile.Read(ref calls));
        finishCleanup.SetResult(true);
        var rejected = await duplicate.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(rejected.HasResult);
        Assert.IsType<InvalidOperationException>(rejected.SetupException);
        Assert.Null(rejected.HandleException);
        Assert.Null(rejected.CleanupException);
        finish.SetResult(true);
        Assert.True((await first.WaitAsync(TimeSpan.FromSeconds(10))).HasResult);

        var afterCompletion = await catalog.Observe(Claim("three", "first")).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(afterCompletion.HasResult);
        Assert.IsType<InvalidOperationException>(afterCompletion.SetupException);
        var fresh = await catalog.Observe(Claim("four", "fresh")).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(fresh.HasResult);
        Assert.Equal(7, fresh.Result);
        Assert.Equal(2, Volatile.Read(ref calls));
        Assert.Equal(4, Volatile.Read(ref releases));
    }
}
