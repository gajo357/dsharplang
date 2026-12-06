using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class AttemptExecutorIsolationTests
{
    private sealed class Actor { }
    private sealed class Lease { }
    private sealed class Scope(Func<ValueTask> release) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => release();
    }
    private static TaskCompletionSource<bool> Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task DirectAndCatalogPathsRejectReuseAndAwaitCleanup()
    {
        var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
        store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        ClaimedAttempt Claim(string name)
        {
            var id = Guid.NewGuid();
            var request = new TargetedRequest("app", name, TargetedOperation.Dispatch, "target", [1], [1], []);
            Assert.Equal(TargetedAcceptKind.Created, store.Accept(request, id, "worker").Kind);
            return new ClaimedAttempt(store.Claim("app", name, id, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromSeconds(30)));
        }
        byte Decode(TargetedRecord record) => Assert.Single(record.Request.Payload);
        var shared = new Actor();
        var started = Gate(); var finish = Gate(); var cleanupStarted = Gate(); var allowCleanup = Gate();
        var directDisposals = 0; var catalogDisposals = 0; var calls = 0;
        var direct = Claim("direct").Run<Scope, Actor, byte, int>("worker", Decode,
            _ => ValueTask.FromResult(new Scope(() => { directDisposals++; return ValueTask.CompletedTask; })),
            _ => shared, async (_, _, _) => { calls++; started.TrySetResult(true); await finish.Task; return 7; });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var catalog = new AttemptExecutionCatalog<int>([
            AttemptExecutionRecipe<int>.Create<Actor, byte>("worker", Decode,
                async (_, scope, token) => await scope.AcquireAsync(_ => ValueTask.FromResult(new Lease()), _ =>
                {
                    catalogDisposals++; cleanupStarted.TrySetResult(true); return new ValueTask(allowCleanup.Task);
                }, token), (_, _) => shared, (_, _, _) => { calls++; return Task.FromResult(0); })
        ]);
        var duplicate = catalog.Observe(Claim("catalog"));
        await cleanupStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(duplicate.IsCompleted);
        Assert.Equal(1, calls);
        allowCleanup.SetResult(true);
        var rejected = await duplicate.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(rejected.HasResult);
        Assert.IsType<InvalidOperationException>(rejected.SetupException);
        Assert.Null(rejected.HandleException);
        Assert.Null(rejected.CleanupException);
        finish.SetResult(true);
        Assert.Equal(7, await direct.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, directDisposals);
        Assert.Equal(1, catalogDisposals);

        var other = new Actor();
        var otherCatalog = new AttemptExecutionCatalog<int>([
            AttemptExecutionRecipe<int>.Create<Actor, byte>("worker", Decode,
                (_, _, _) => ValueTask.CompletedTask, (_, _) => other,
                (_, _, _) => { calls++; return Task.FromResult(9); })
        ]);
        Assert.Equal(9, (await otherCatalog.Observe(Claim("other"))).Result);
        var cleanupFault = new InvalidOperationException("cleanup wins in throwing path");
        var rejectedDirect = Claim("direct-after-catalog").Run<Scope, Actor, byte, int>("worker", Decode,
            _ => ValueTask.FromResult(new Scope(() => ValueTask.FromException(cleanupFault))),
            _ => other, (_, _, _) => { calls++; return Task.FromResult(0); });
        Assert.Same(cleanupFault, await Assert.ThrowsAsync<InvalidOperationException>(() => rejectedDirect));
        var observed = await Claim("observe-after-catalog").Observe<Scope, Actor, byte, int>("worker", Decode,
            _ => ValueTask.FromResult(new Scope(() => ValueTask.CompletedTask)),
            _ => other, (_, _, _) => { calls++; return Task.FromResult(0); });
        Assert.False(observed.HasResult);
        Assert.IsType<InvalidOperationException>(observed.SetupException);
        Assert.Equal(2, calls);
    }
}
