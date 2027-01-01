using System.Reflection;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;
using Reader = DSharp.SpecializedExecutionFixture.__DSharp_Interface_0;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqlitePublicationPassTests
{
    private const string App = "publication-execution";
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan BarrierTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task ReopenedPassProcessesPartialFanOutAndRetainsIndependentOutcomes()
    {
        using var file = CreateFile();
        string receipt, targeted;
        string original;
        await using (var initial = await Start(file))
        {
            receipt = await Submit(initial, "Publish", "partial");
            targeted = await Submit(initial, "Submit", "targeted");
            original = Assert.Single(Store(initial).ExpandPendingPublications(1)).ToString("D");
        }

        await using var resumed = await Start(file, reverse: true);
        var provider = Get(resumed, "Provider");
        var calls = 0;
        Set(provider, "Read", (Func<int, Task<int>>)(value => ++calls == 1
            ? Task.FromException<int>(new IOException("handler fault")) : Task.FromResult(value)));
        var worker = Worker(resumed);
        var first = Assert.IsType<ActorSqlitePublicationPass>(await worker.RunPassAsync(1, 1));
        var expanded = Assert.Single(first.ExpandedInvocations).ToString("D");
        Assert.NotEqual(original, expanded);
        var failed = Assert.Single(first.Attempts);
        var second = Assert.IsType<ActorSqlitePublicationPass>(await worker.RunPassAsync(1, 1));
        Assert.Empty(second.ExpandedInvocations);
        var completed = Assert.Single(second.Attempts);
        Assert.Equal(new[] { original, expanded }.Order(StringComparer.Ordinal),
            new[] { failed.InvocationId, completed.InvocationId }.Order(StringComparer.Ordinal));

        var fault = AssertExit(failed, ActorSqliteExitDisposition.Failed, receipt);
        var result = AssertExit(completed, ActorSqliteExitDisposition.Completed, receipt);
        Assert.NotEqual(fault.Work.SubscriptionId, result.Work.SubscriptionId);
        Assert.Equal(2, calls);
        Assert.Equal(2, Get(provider, "Releases"));
        Assert.Equal(receipt, await Submit(resumed, "Publish", "partial"));
        Assert.Equal(0, Get(provider, "PredicateVisits"));
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await worker.TryRunAsync(targeted)).Status);
        AssertIdle(await worker.RunPassAsync(2, 2));
    }

    [Fact]
    public async Task CompetingPassesLetAnotherHostCompleteAnIndependentPeer()
    {
        using var file = CreateFile();
        await using var first = await Start(file);
        await using var second = await Start(file);
        var receipt = await Submit(first, "Publish", "competing");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        Set(Get(first, "Provider"), "Read", (Func<int, Task<int>>)(_ =>
        {
            entered.SetResult();
            return release.Task;
        }));

        var held = Worker(first).RunPassAsync(1, 1);
        ActorSqlitePublicationAttempt peer;
        try
        {
            await entered.Task.WaitAsync(BarrierTimeout);
            var competing = Assert.IsType<ActorSqlitePublicationPass>(
                await Worker(second).RunPassAsync(2, 2).WaitAsync(BarrierTimeout));
            Assert.Single(competing.ExpandedInvocations);
            peer = Assert.Single(competing.Attempts);
            AssertExit(peer, ActorSqliteExitDisposition.Completed, receipt);
        }
        finally
        {
            release.TrySetResult(9);
        }
        var original = Assert.Single(Assert.IsType<ActorSqlitePublicationPass>(await held.WaitAsync(BarrierTimeout)).Attempts);
        Assert.NotEqual(peer.InvocationId, original.InvocationId);
        AssertExit(original, ActorSqliteExitDisposition.Completed, receipt);
        AssertIdle(await Worker(second).RunPassAsync(2, 2));
    }

    [Fact]
    public async Task InvalidCancelledAndStoppedPassesLeaveUnstartedWorkAvailable()
    {
        using var file = CreateFile();
        string receipt;
        await using (var initial = await Start(file))
        {
            receipt = await Submit(initial, "Publish", "cancellation");
            var worker = Worker(initial);
            Assert.Throws<ArgumentOutOfRangeException>(() => { _ = worker.RunPassAsync(0, 1); });
            Assert.Throws<ArgumentOutOfRangeException>(() => { _ = worker.RunPassAsync(1, 0); });
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            Assert.Throws<OperationCanceledException>(() => { _ = worker.RunPassAsync(2, 2, cancelled.Token); });

            var unboundStore = new ActorSqliteTargetedIntake(Assert.IsType<string>(Get(file, "Path")), App,
                TimeSpan.FromDays(1), Assert.IsAssignableFrom<TimeProvider>(Get(file, "Clock")));
            var unboundWorker = Assert.IsType<ActorSqlitePublicationExecutor<Reader>>(Activator.CreateInstance(
                typeof(ActorSqlitePublicationExecutor<Reader>), Instance, binder: null,
                [Get(initial, "Binding"), unboundStore, Lease], culture: null));
            Assert.Null(await unboundWorker.RunPassAsync(2, 2));

            await initial.DisposeAsync();
            Assert.Null(await worker.RunPassAsync(2, 2));
            Assert.Empty(Store(initial).OpenPublicationOwnership(Lease).ReadEligibleInvocations(2));
        }

        await using (var interrupted = await Start(file))
        {
            using var cancellation = new CancellationTokenSource();
            var provider = Get(interrupted, "Provider");
            Set(provider, "Read", (Func<int, Task<int>>)(value =>
            {
                cancellation.Cancel();
                return Task.FromResult(value);
            }));
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                Worker(interrupted).RunPassAsync(2, 2, cancellation.Token));
            Assert.Equal([9], Assert.IsType<List<int>>(Get(provider, "Reads")));
            Assert.Single(Store(interrupted).OpenPublicationOwnership(Lease).ReadEligibleInvocations(2));
        }

        await using var reopened = await Start(file);
        var remaining = Assert.IsType<ActorSqlitePublicationPass>(await Worker(reopened).RunPassAsync(2, 2));
        Assert.Empty(remaining.ExpandedInvocations);
        AssertExit(Assert.Single(remaining.Attempts), ActorSqliteExitDisposition.Completed, receipt);
        AssertIdle(await Worker(reopened).RunPassAsync(2, 2));
    }

    [Fact]
    public async Task ACommittedEmptyPublicationExposesNoWorkToThePass()
    {
        using var file = CreateFile();
        await using var host = await Start(file);
        var runtime = typeof(IActorDispatcher).Assembly;
        var request = Activator.CreateInstance(runtime.GetType("DSharp.Runtime.PublicationRequest", throwOnError: true)!,
            Instance, binder: null, [App, "empty", new byte[] { 1 }, new byte[] { 2 }, Array.Empty<byte>()], culture: null);
        var select = typeof(ActorSqlitePublicationPassTests).GetMethod(nameof(EmptyIntents), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(runtime.GetType("DSharp.Runtime.PublicationIntent", throwOnError: true)!).Invoke(null, null);
        var store = Store(host);
        var receipt = store.GetType().GetMethod("AcceptPublication", Instance)!.Invoke(store, [request, select])!;
        Assert.NotEqual(Guid.Empty, Assert.IsType<Guid>(Get(Get(receipt, "Record"), "PublicationId")));
        AssertIdle(await Worker(host).RunPassAsync(2, 2));
        Assert.Empty(Assert.IsType<List<int>>(Get(Get(host, "Provider"), "Reads")));
    }

    private static Func<T[]> EmptyIntents<T>() => () => [];

    private static void AssertIdle(ActorSqlitePublicationPass? result)
    {
        var pass = Assert.IsType<ActorSqlitePublicationPass>(result);
        Assert.Empty(pass.ExpandedInvocations);
        Assert.Empty(pass.Attempts);
    }

    private static ActorSqliteAttemptExit AssertExit(ActorSqlitePublicationAttempt attempt,
        ActorSqliteExitDisposition disposition, string receipt)
    {
        Assert.Equal(ActorSqliteExecutionStatus.Exited, attempt.Result.Status);
        var exit = Assert.IsType<ActorSqliteAttemptExit>(attempt.Result.Exit);
        Assert.Equal(disposition, exit.Disposition);
        Assert.Equal(receipt, exit.Work.PublicationId);
        Assert.Equal("first-id", exit.Work.SelectedActorId);
        Assert.Null(exit.Work.ParentInvocationId);
        Assert.Null(exit.Work.ParentAttemptId);
        return exit;
    }

    // Reuse the existing generated execution fixture without altering its tests.
    private static readonly Type Fixture = typeof(ActorSqlitePublicationExecutionTests);
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static IDisposable CreateFile() => Assert.IsAssignableFrom<IDisposable>(
        Activator.CreateInstance(Fixture.GetNestedType("StoreFile", BindingFlags.NonPublic)!, nonPublic: true));
    private static async Task<IAsyncDisposable> Start(IDisposable file, bool reverse = false)
    {
        var start = (Task)Fixture.GetMethod("Start", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [file, reverse, false, "request-v1"])!;
        await start;
        return Assert.IsAssignableFrom<IAsyncDisposable>(Get(start, "Result"));
    }
    private static Task<string> Submit(IAsyncDisposable host, string method, string id) =>
        (Task<string>)host.GetType().GetMethod(method, Instance)!.Invoke(host, [id, 9])!;
    private static ActorSqliteTargetedIntake Store(IAsyncDisposable host) =>
        Assert.IsType<ActorSqliteTargetedIntake>(Get(host, "Store"));
    private static ActorSqlitePublicationExecutor<Reader> Worker(IAsyncDisposable host) =>
        Assert.IsType<ActorSqlitePublicationExecutor<Reader>>(Get(host, "Worker"));
    private static object Get(object owner, string name) =>
        owner.GetType().GetProperty(name, Instance) is { } property
            ? property.GetValue(owner)! : owner.GetType().GetField(name, Instance)!.GetValue(owner)!;
    private static void Set(object owner, string name, object value) => owner.GetType().GetProperty(name, Instance)!.SetValue(owner, value);
}
