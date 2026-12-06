using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class AttemptCrossCatalogIsolationTests
{
    private sealed class Actor
    {
        public override bool Equals(object? other) => other is Actor;
        public override int GetHashCode() => 1;
    }
    private sealed class Lease { }
    private static TaskCompletionSource<bool> Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task CatalogsAtomicallyRejectSharedActorAcrossResultTypes()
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

        using var bothFactories = new Barrier(2);
        var shared = new Actor();
        var bothReleasing = Gate();
        var allowCleanup = Gate();
        var releaseCount = 0;
        var handleCount = 0;
        Actor SharedFactory()
        {
            if (!bothFactories.SignalAndWait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Factories did not overlap.");
            return shared;
        }
        async ValueTask Configure(AttemptInvocationContext _, AttemptResourceScope scope, CancellationToken token) =>
            await scope.AcquireAsync(_ => ValueTask.FromResult(new Lease()), _ =>
            {
                if (Interlocked.Increment(ref releaseCount) == 2) bothReleasing.TrySetResult(true);
                return new ValueTask(allowCleanup.Task);
            }, token);
        var numbers = new AttemptExecutionCatalog<int>([
            AttemptExecutionRecipe<int>.Create<Actor, byte>("number", r => Assert.Single(r.Request.Payload), Configure,
                (_, _) => SharedFactory(), (_, _, _) => { Interlocked.Increment(ref handleCount); return Task.FromResult(7); })
        ]);
        var strings = new AttemptExecutionCatalog<string>([
            AttemptExecutionRecipe<string>.Create<Actor, byte>("string", r => Assert.Single(r.Request.Payload), Configure,
                (_, _) => SharedFactory(), (_, _, _) => { Interlocked.Increment(ref handleCount); return Task.FromResult("seven"); })
        ]);
        var numberClaim = Claim("one", "number");
        var stringClaim = Claim("two", "string");
        var first = Task.Factory.StartNew(() => numbers.Observe(numberClaim), CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        var second = Task.Factory.StartNew(() => strings.Observe(stringClaim), CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        await bothReleasing.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);
        Assert.Equal(1, Volatile.Read(ref handleCount));
        allowCleanup.SetResult(true);
        var number = await first.WaitAsync(TimeSpan.FromSeconds(10));
        var text = await second.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.NotEqual(number.HasResult, text.HasResult);
        Assert.Equal(1, new Exception?[] { number.SetupException, text.SetupException }.Count(e => e is InvalidOperationException));
        Assert.Null(number.HandleException);
        Assert.Null(text.HandleException);
        Assert.Null(number.CleanupException);
        Assert.Null(text.CleanupException);
        Assert.Equal(2, Volatile.Read(ref releaseCount));

        AttemptExecutionCatalog<int> ForActor(Actor actor) => new([
            AttemptExecutionRecipe<int>.Create<Actor, byte>("later", r => Assert.Single(r.Request.Payload),
                (_, _, _) => ValueTask.CompletedTask, (_, _) => actor, (_, _, _) => Task.FromResult(9))
        ]);
        var repeated = await ForActor(shared).Observe(Claim("three", "later")).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(repeated.HasResult);
        Assert.IsType<InvalidOperationException>(repeated.SetupException);
        var left = new Actor();
        var right = new Actor();
        Assert.Equal(left, right); // Value equality is intentionally not reference identity.
        Assert.True((await ForActor(left).Observe(Claim("four", "later"))).HasResult);
        Assert.True((await ForActor(right).Observe(Claim("five", "later"))).HasResult);
    }
}
