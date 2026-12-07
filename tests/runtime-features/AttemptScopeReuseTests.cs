using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class AttemptScopeReuseTests
{
    private sealed class Actor { }
    private sealed class Scope(Func<ValueTask> release) : IAsyncDisposable
    {
        internal int Disposals;
        public ValueTask DisposeAsync() { Interlocked.Increment(ref Disposals); return release(); }
        public override bool Equals(object? other) => other is Scope;
        public override int GetHashCode() => 1;
    }

    private static TaskCompletionSource<bool> Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task ReusedScopeCannotRunOrDisposeAnotherAttempt()
    {
        var entered = Gate(); var finish = Gate(); var releasing = Gate(); var allowRelease = Gate();
        var scope = new Scope(() => { releasing.TrySetResult(true); return new ValueTask(allowRelease.Task); });
        var actors = 0; var handles = 0;
        Actor Create(Scope _) { Interlocked.Increment(ref actors); return new Actor(); }
        Task<int> Immediate(Actor _, int message, CancellationToken token)
        { Interlocked.Increment(ref handles); return Task.FromResult(message); }
        var owner = ScopedAttemptExecutor.Run<Scope, Actor, int, int>(7, _ => ValueTask.FromResult(scope), Create,
            async (_, value, _) => { Interlocked.Increment(ref handles); entered.TrySetResult(true); await finish.Task; return value; });
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var duplicateTask = ScopedAttemptExecutor.Observe<Scope, Actor, int, int>(9,
                _ => ValueTask.FromResult(scope), Create, Immediate);
            var completed = await Task.WhenAny(duplicateTask, releasing.Task).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Same(duplicateTask, completed);
            var duplicate = await duplicateTask;
            Assert.False(duplicate.HasResult);
            Assert.IsType<InvalidOperationException>(duplicate.SetupException);
            Assert.Null(duplicate.HandleException);
            Assert.Null(duplicate.CleanupException);
            Assert.Equal(1, actors);
            Assert.Equal(1, handles);
            Assert.Equal(0, scope.Disposals);

            finish.TrySetResult(true);
            await releasing.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(owner.IsCompleted);
            await Assert.ThrowsAsync<InvalidOperationException>(() => ScopedAttemptExecutor.Run<Scope, Actor, int, int>(1,
                _ => ValueTask.FromResult(scope), Create, Immediate));
            Assert.Equal(1, scope.Disposals);
            allowRelease.TrySetResult(true);
            Assert.Equal(7, await owner.WaitAsync(TimeSpan.FromSeconds(10)));
            var after = await ScopedAttemptExecutor.Observe<Scope, Actor, int, int>(1,
                _ => ValueTask.FromResult(scope), Create, Immediate);
            Assert.IsType<InvalidOperationException>(after.SetupException);
            Assert.Equal(1, scope.Disposals);

            // Equality overrides do not conflate two separately acquired scopes.
            var left = new Scope(() => ValueTask.CompletedTask);
            var right = new Scope(() => ValueTask.CompletedTask);
            Assert.Equal(left, right);
            var first = await ScopedAttemptExecutor.Observe<Scope, Actor, int, int>(10,
                _ => ValueTask.FromResult(left), Create, Immediate);
            var second = await ScopedAttemptExecutor.Run<Scope, Actor, int, int>(11,
                _ => ValueTask.FromResult(right), Create, Immediate);
            Assert.Equal(10, first.Result);
            Assert.Equal(11, second);
            Assert.Equal(1, left.Disposals);
            Assert.Equal(1, right.Disposals);

            // Competing observed paths have one winner even when they start together.
            var raceScope = new Scope(() => ValueTask.CompletedTask);
            var start = Gate(); var raceEntered = Gate(); var raceFinish = Gate();
            var raceActors = 0; var raceHandles = 0;
            async Task<AttemptObservation<int>> Race(int value)
            {
                await start.Task;
                return await ScopedAttemptExecutor.Observe<Scope, Actor, int, int>(value,
                    _ => ValueTask.FromResult(raceScope), _ => { Interlocked.Increment(ref raceActors); return new Actor(); },
                    async (_, message, _) => { Interlocked.Increment(ref raceHandles); raceEntered.TrySetResult(true); await raceFinish.Task; return message; });
            }
            var raceOne = Race(1); var raceTwo = Race(2);
            start.TrySetResult(true);
            await raceEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var loser = await Task.WhenAny(raceOne, raceTwo).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.IsType<InvalidOperationException>((await loser).SetupException);
            Assert.Equal(1, raceActors);
            Assert.Equal(1, raceHandles);
            Assert.Equal(0, raceScope.Disposals);
            raceFinish.TrySetResult(true);
            var raceResults = await Task.WhenAll(raceOne, raceTwo).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Single(raceResults, result => result.HasResult);
            Assert.Equal(1, raceScope.Disposals);

            var setupFault = new InvalidOperationException("controlled factory failure");
            var setupRelease = Gate(); var setupStarted = Gate();
            var failedScope = new Scope(() => { setupStarted.TrySetResult(true); return new ValueTask(setupRelease.Task); });
            var failed = ScopedAttemptExecutor.Observe<Scope, Actor, int, int>(1,
                _ => ValueTask.FromResult(failedScope), _ => throw setupFault, Immediate);
            await setupStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(failed.IsCompleted);
            await Assert.ThrowsAsync<InvalidOperationException>(() => ScopedAttemptExecutor.Run<Scope, Actor, int, int>(1,
                _ => ValueTask.FromResult(failedScope), Create, Immediate));
            Assert.Equal(1, failedScope.Disposals);
            setupRelease.TrySetResult(true);
            var failure = await failed.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Same(setupFault, failure.SetupException);
            Assert.Null(failure.CleanupException);
        }
        finally
        {
            finish.TrySetResult(true);
            allowRelease.TrySetResult(true);
        }
    }
}
