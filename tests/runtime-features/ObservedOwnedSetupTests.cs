using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class OwnedSetupTests
{
    private sealed class Actor;
    private sealed class Resource(string name) { internal string Name { get; } = name; }
    private static TaskCompletionSource<bool> Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task RetainsBothFaults()
    {
        var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
        store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        ClaimedAttempt Claim(string key)
        {
            var id = Guid.NewGuid();
            var request = new TargetedRequest("app", key, TargetedOperation.Dispatch, "target", [7], [1], []);
            Assert.Equal(TargetedAcceptKind.Created, store.Accept(request, id, "worker").Kind);
            return new ClaimedAttempt(store.Claim("app", key, id, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromSeconds(30)));
        }
        var setup = new InvalidOperationException("setup");
        var cleanup = new InvalidOperationException("cleanup");
        var started = Signal(); var proceed = Signal();
        var releases = new List<string>(); var actors = 0; var handles = 0;
        var selected = Claim("partial");
        Task<AttemptObservation<int>> Start(string implementation) => selected.ObserveOwned<Actor, byte, int>(implementation,
            record => Assert.Single(record.Request.Payload),
            async (scope, token) =>
            {
                await scope.AcquireAsync(_ => ValueTask.FromResult(new Resource("first")),
                    item => { releases.Add(item.Name); return ValueTask.FromException(cleanup); }, token);
                await scope.AcquireAsync(_ => ValueTask.FromResult(new Resource("second")),
                    async item => { releases.Add(item.Name); started.SetResult(true); await proceed.Task; }, token);
                await scope.AcquireAsync<Resource>(_ => ValueTask.FromException<Resource>(setup), _ => ValueTask.CompletedTask, token);
            },
            _ => { actors++; return new Actor(); },
            (_, message, _) => { handles++; return Task.FromResult((int)message); });
        Assert.Throws<InvalidOperationException>(() => { _ = Start("wrong"); });
        var pending = Start("worker");
        Assert.Throws<InvalidOperationException>(() => { _ = Start("worker"); });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(pending.IsCompleted); Assert.Equal(new[] { "second" }, releases);
        Assert.Equal(0, actors); Assert.Equal(0, handles);
        proceed.SetResult(true);
        var partial = await pending.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(partial.HasResult); Assert.Same(setup, partial.SetupException);
        Assert.Null(partial.HandleException); Assert.Same(cleanup, partial.CleanupException);
        Assert.Equal(new[] { "second", "first" }, releases); Assert.Equal(0, actors); Assert.Equal(0, handles);

        var success = await Claim("success").ObserveOwned<Actor, byte, int>("worker",
            record => Assert.Single(record.Request.Payload), (_, _) => ValueTask.CompletedTask,
            _ => { actors++; return new Actor(); }, (_, value, _) => { handles++; return Task.FromResult((int)value); });
        Assert.True(success.HasResult); Assert.Equal(7, success.Result);
        Assert.Null(success.SetupException); Assert.Null(success.HandleException); Assert.Null(success.CleanupException);

        var handleFault = new InvalidOperationException("handle");
        var failed = await Claim("handle").ObserveOwned<Actor, byte, int>("worker",
            record => Assert.Single(record.Request.Payload),
            async (scope, token) => { await scope.AcquireAsync(_ => ValueTask.FromResult(new Resource("owned")), _ => ValueTask.FromException(cleanup), token); },
            _ => { actors++; return new Actor(); }, (_, _, _) => { handles++; return Task.FromException<int>(handleFault); });
        Assert.False(failed.HasResult); Assert.Null(failed.SetupException);
        Assert.Same(handleFault, failed.HandleException); Assert.Same(cleanup, failed.CleanupException);
        Assert.Equal(2, actors); Assert.Equal(2, handles);

        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var cancelledError = new OperationCanceledException("cancel", cancellation.Token);
        var cancelled = await Claim("cancel").ObserveOwned<Actor, byte, int>("worker",
            record => Assert.Single(record.Request.Payload),
            (_, token) => { Assert.Equal(cancellation.Token, token); return ValueTask.FromException(cancelledError); },
            _ => { actors++; return new Actor(); }, (_, _, _) => { handles++; return Task.FromResult(0); }, cancellation.Token);
        Assert.False(cancelled.HasResult); Assert.Same(cancelledError, cancelled.SetupException);
        Assert.Null(cancelled.HandleException); Assert.Null(cancelled.CleanupException);
        Assert.Equal(2, actors); Assert.Equal(2, handles);
    }
}
