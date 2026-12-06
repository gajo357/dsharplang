using System.Collections.Concurrent;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class AttemptExecutionCatalogTests
{
    private sealed record ActorA(int Instance);
    private sealed record ActorB(int Instance);
    private sealed class Lease { }
    private static TaskCompletionSource<T> Gate<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static ClaimedAttempt Claim(VolatileTargetedStore store, string submission, string selection, byte payload)
    {
        var request = new TargetedRequest("app", submission, TargetedOperation.Dispatch, "target", [payload], [1], []);
        var id = Guid.NewGuid();
        Assert.Equal(TargetedAcceptKind.Created, store.Accept(request, id, selection).Kind);
        return new ClaimedAttempt(store.Claim("app", submission, id, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public async Task RecordedSelectionUsesOnlyItsFrozenRecipe()
    {
        var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
        store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var events = new ConcurrentQueue<string>();
        var firstGate = Gate<int>();
        var secondGate = Gate<int>();
        var firstRelease = Gate<bool>();
        var secondRelease = Gate<bool>();
        var startedA = Gate<bool>();
        var startedB = Gate<bool>();
        var releaseStartedA = Gate<bool>();
        var releaseStartedB = Gate<bool>();
        var createdA = 0;
        var createdB = 0;
        var recipeA = AttemptExecutionRecipe<int>.Create<ActorA, byte>("selected-A",
            record => { events.Enqueue("decode-A"); return Assert.Single(record.Request.Payload); },
            async (context, scope, token) =>
            {
                Assert.Equal("selected-A", context.SelectedImplementation);
                await scope.AcquireAsync(_ => ValueTask.FromResult(new Lease()), _ =>
                {
                    events.Enqueue("release-A"); releaseStartedA.TrySetResult(true);
                    return new ValueTask(firstRelease.Task);
                }, token);
            },
            (_, _) => new ActorA(Interlocked.Increment(ref createdA)),
            (actor, message, _) => { Assert.Equal(1, actor.Instance); Assert.Equal(11, message); events.Enqueue("handle-A"); startedA.TrySetResult(true); return firstGate.Task; });
        var recipeB = AttemptExecutionRecipe<int>.Create<ActorB, byte>("selected-B",
            record => { events.Enqueue("decode-B"); return Assert.Single(record.Request.Payload); },
            async (context, scope, token) =>
            {
                Assert.Equal("selected-B", context.SelectedImplementation);
                await scope.AcquireAsync(_ => ValueTask.FromResult(new Lease()), _ =>
                {
                    events.Enqueue("release-B"); releaseStartedB.TrySetResult(true);
                    return new ValueTask(secondRelease.Task);
                }, token);
            },
            (_, _) => new ActorB(Interlocked.Increment(ref createdB)),
            (actor, message, _) => { Assert.Equal(1, actor.Instance); Assert.Equal(22, message); events.Enqueue("handle-B"); startedB.TrySetResult(true); return secondGate.Task; });
        Assert.Throws<ArgumentException>(() => new AttemptExecutionCatalog<int>([recipeA, recipeA]));
        var source = new List<AttemptExecutionRecipe<int>> { recipeA, recipeB };
        var catalog = new AttemptExecutionCatalog<int>(source);
        source.Clear(); // Later mutation must not alter the frozen lookup.
        var first = Claim(store, "one", "selected-A", 11);
        var second = Claim(store, "two", "selected-B", 22);
        var lowerCase = AttemptExecutionRecipe<int>.Create<ActorA, byte>("selected-a",
            record => { events.Enqueue("wrong-decode"); return Assert.Single(record.Request.Payload); },
            (_, _, _) => ValueTask.CompletedTask, (_, _) => new ActorA(0),
            (_, _, _) => { events.Enqueue("wrong-handle"); return Task.FromResult(0); });
        var wrongCase = new AttemptExecutionCatalog<int>([lowerCase]);
        Assert.Throws<InvalidOperationException>(() => { _ = wrongCase.Observe(first); });
        Assert.Empty(events); // A missing selection neither decodes nor consumes the claim.
        var firstPending = catalog.Observe(first);
        var secondPending = catalog.Observe(second);
        await Task.WhenAll(startedA.Task, startedB.Task).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Throws<InvalidOperationException>(() => { _ = catalog.Observe(first); });
        Assert.Equal(1, createdA);
        Assert.Equal(1, createdB);
        Assert.False(firstPending.IsCompleted);
        Assert.False(secondPending.IsCompleted);
        var fault = new InvalidOperationException("selected B fault");
        secondGate.SetException(fault);
        await releaseStartedB.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(secondPending.IsCompleted);
        secondRelease.SetResult(true);
        var secondResult = await secondPending.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(secondResult.HasResult);
        Assert.Same(fault, secondResult.HandleException);
        Assert.Null(secondResult.CleanupException);
        Assert.False(firstPending.IsCompleted);
        firstGate.SetResult(110);
        await releaseStartedA.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(firstPending.IsCompleted);
        firstRelease.SetResult(true);
        var firstResult = await firstPending.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(firstResult.HasResult);
        Assert.Equal(110, firstResult.Result);
        Assert.Null(firstResult.HandleException);
        Assert.Null(firstResult.CleanupException);
        Assert.Equal(1, events.Count(value => value == "decode-A"));
        Assert.Equal(1, events.Count(value => value == "decode-B"));
        Assert.Equal(1, events.Count(value => value == "handle-A"));
        Assert.Equal(1, events.Count(value => value == "handle-B"));
        Assert.Equal(1, events.Count(value => value == "release-A"));
        Assert.Equal(1, events.Count(value => value == "release-B"));

        var decodeError = new InvalidOperationException("decode failed");
        var setupError = new InvalidOperationException("setup failed");
        var cleanupError = new InvalidOperationException("cleanup failed");
        var unintended = 0;
        var cleanupCount = 0;
        var decodeFailure = AttemptExecutionRecipe<int>.Create<ActorA, byte>("decode-failure",
            _ => throw decodeError,
            (_, _, _) => { unintended++; return ValueTask.CompletedTask; },
            (_, _) => { unintended++; return new ActorA(0); },
            (_, _, _) => { unintended++; return Task.FromResult(0); });
        var setupFailure = AttemptExecutionRecipe<int>.Create<ActorA, byte>("setup-failure",
            record => Assert.Single(record.Request.Payload),
            async (_, scope, token) =>
            {
                await scope.AcquireAsync(_ => ValueTask.FromResult(new Lease()), _ =>
                {
                    cleanupCount++;
                    return ValueTask.FromException(cleanupError);
                }, token);
                throw setupError;
            },
            (_, _) => { unintended++; return new ActorA(0); },
            (_, _, _) => { unintended++; return Task.FromResult(0); });
        var failureCatalog = new AttemptExecutionCatalog<int>([decodeFailure, setupFailure, recipeB]);
        var failedDecodeClaim = Claim(store, "decode-failure", "decode-failure", 1);
        var decodedFailure = await failureCatalog.Observe(failedDecodeClaim).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(decodedFailure.HasResult);
        Assert.Same(decodeError, decodedFailure.SetupException);
        Assert.Null(decodedFailure.HandleException);
        Assert.Null(decodedFailure.CleanupException);
        Assert.Throws<InvalidOperationException>(() => { _ = failureCatalog.Observe(failedDecodeClaim); });
        var failedSetup = await failureCatalog.Observe(Claim(store, "setup-failure", "setup-failure", 2)).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(failedSetup.HasResult);
        Assert.Same(setupError, failedSetup.SetupException);
        Assert.Same(cleanupError, failedSetup.CleanupException);
        Assert.Null(failedSetup.HandleException);
        Assert.Equal(1, cleanupCount);
        Assert.Equal(0, unintended);
        Assert.Equal(1, createdB); // No alternative recipe ran after either failure.
    }
}
