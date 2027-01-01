using System.Reflection;
using DSharp.Runtime.Sqlite;
using Xunit;
using Reader = DSharp.SpecializedExecutionFixture.__DSharp_Interface_0;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqlitePublicationDiscoveryTests
{
    private const string App = "publication-execution";
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan BarrierTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task ReopenedReadersDiscoverBoundedWorkAndTheClaimFencesACompetingExecutor()
    {
        using var file = CreateFile();
        string publication;
        string[] materialized;
        await using (var initial = await Start(file))
        {
            publication = await Submit(initial, "Publish", "materialized");
            materialized = Store(initial).ExpandPendingPublications(2).Select(id => id.ToString("D"))
                .Order(StringComparer.Ordinal).ToArray();
            Assert.Equal(2, materialized.Length);
            await Submit(initial, "Submit", "targeted");
            await Submit(initial, "Publish", "still-pending");
        }

        await using var first = await Start(file, reverse: true);
        await using var second = await Start(file, reverse: true);
        var firstOwner = Store(first).OpenPublicationOwnership(Lease);
        var secondOwner = Store(second).OpenPublicationOwnership(Lease);
        Assert.Throws<ArgumentOutOfRangeException>(() => firstOwner.ReadEligibleInvocations(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => firstOwner.ReadEligibleInvocations(-1));
        var candidate = Assert.Single(firstOwner.ReadEligibleInvocations(1));
        Assert.Equal(materialized[0], candidate);
        Assert.Equal(candidate, Assert.Single(secondOwner.ReadEligibleInvocations(1)));
        Assert.Equal(materialized, secondOwner.ReadEligibleInvocations(10));

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        Set(Get(first, "Provider"), "Read", (Func<int, Task<int>>)(_ =>
        {
            entered.SetResult();
            return resume.Task;
        }));

        var held = Worker(first).TryRunAsync(candidate);
        try
        {
            await entered.Task.WaitAsync(BarrierTimeout);
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await Worker(second).TryRunAsync(candidate)).Status);
            var peer = Assert.Single(secondOwner.ReadEligibleInvocations(1));
            Assert.Equal(materialized[1], peer);
            AssertPinned(Completed(await Worker(second).TryRunAsync(peer)), publication);
            Assert.Empty(secondOwner.ReadEligibleInvocations(10));
        }
        finally
        {
            resume.TrySetResult(9);
        }

        AssertPinned(Completed(await held.WaitAsync(BarrierTimeout)), publication);
        Assert.Empty(firstOwner.ReadEligibleInvocations(10));
        Assert.Equal(2, Store(second).ExpandPendingPublications(10).Count);
        Assert.Equal(2, secondOwner.ReadEligibleInvocations(10).Count);
    }

    [Fact]
    public async Task DiscoveryUsesThePersistedRetryDeadlineAndExcludesBlockedAndCancelledWork()
    {
        using var file = CreateFile();
        string retry, blocked, cancelled, publication;
        await using (var initial = await Start(file))
        {
            publication = await Submit(initial, "Publish", "delayed");
            retry = Assert.Single(Store(initial).ExpandPendingPublications(1)).ToString("D");
            blocked = Assert.Single(Store(initial).ExpandPendingPublications(1)).ToString("D");
            await Submit(initial, "Publish", "cancellation");
            var extra = Store(initial).ExpandPendingPublications(2).Select(id => id.ToString("D")).ToArray();
            Assert.Equal(2, extra.Length);
            cancelled = extra[0];
            Completed(await Worker(initial).TryRunAsync(extra[1]));
        }

        await using var missingPin = await Start(file, omitFirst: true);
        var owner = Store(missingPin).OpenPublicationOwnership(Lease);
        var started = Assert.IsType<ActorSqliteClaim>(owner.Claim(retry)).Lease;
        var refused = await Worker(missingPin).TryRunAsync(blocked);
        Assert.Equal(ActorSqliteExecutionStatus.Blocked, refused.Status);
        SetCancellationRequest(file, cancelled);
        Assert.Null(owner.Claim(cancelled));

        var expires = new DateTimeOffset(started.UntilUtcTicks, TimeSpan.Zero);
        var clock = Get(file, "Clock");
        Set(clock, "Now", expires);
        Assert.Empty(owner.ReadEligibleInvocations(10));
        Assert.Equal(started, owner.ObserveRunning(retry));
        var delay = TimeSpan.FromSeconds(5);
        Assert.True(owner.RecoverExpired(started, delay));

        await using var restored = await Start(file);
        var reopened = Store(restored).OpenPublicationOwnership(Lease);
        var deadline = expires + delay;
        Set(clock, "Now", deadline.AddTicks(-1));
        Assert.Empty(reopened.ReadEligibleInvocations(10));
        Set(clock, "Now", deadline);
        Assert.Equal(retry, Assert.Single(reopened.ReadEligibleInvocations(10)));
        AssertPinned(Completed(await Worker(restored).TryRunAsync(retry)), publication);
        Assert.Empty(reopened.ReadEligibleInvocations(10));
        Assert.Equal(Assert.IsType<ActorSqliteExecutionBlock>(refused.Block).Id,
            Assert.IsType<ActorSqliteExecutionBlock>(Worker(restored).ReadBlock(blocked)).Id);
    }

    private static ActorSqliteAttemptExit Completed(ActorSqliteExecutionResult result)
    {
        Assert.Equal(ActorSqliteExecutionStatus.Exited, result.Status);
        var exit = Assert.IsType<ActorSqliteAttemptExit>(result.Exit);
        Assert.Equal(ActorSqliteExitDisposition.Completed, exit.Disposition);
        return exit;
    }

    private static void AssertPinned(ActorSqliteAttemptExit exit, string publication)
    {
        Assert.Equal("first-id", exit.Work.SelectedActorId);
        Assert.Equal(publication, exit.Work.PublicationId);
        Assert.Null(exit.Work.ParentInvocationId);
        Assert.Null(exit.Work.ParentAttemptId);
    }

    private static void SetCancellationRequest(IDisposable file, string invocation)
    {
        using var connection = ActorSqliteDatabase.OpenBound(Assert.IsType<string>(Get(file, "Path")), App);
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE actor_invocation_lifecycle SET cancellation_requested = 1
            WHERE application_id = $app AND invocation_id = $invocation
            """;
        command.Parameters.AddWithValue("$app", App);
        command.Parameters.AddWithValue("$invocation", invocation);
        Assert.Equal(1, command.ExecuteNonQuery());
    }

    // Reuse the generated execution fixture without changing its existing tests.
    private static readonly Type Fixture = typeof(ActorSqlitePublicationExecutionTests);
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static IDisposable CreateFile() => Assert.IsAssignableFrom<IDisposable>(
        Activator.CreateInstance(Fixture.GetNestedType("StoreFile", BindingFlags.NonPublic)!, nonPublic: true));
    private static async Task<IAsyncDisposable> Start(IDisposable file, bool reverse = false, bool omitFirst = false)
    {
        var start = (Task)Fixture.GetMethod("Start", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [file, reverse, omitFirst, "request-v1"])!;
        await start;
        return Assert.IsAssignableFrom<IAsyncDisposable>(Get(start, "Result"));
    }
    private static Task<string> Submit(IAsyncDisposable host, string method, string id) =>
        (Task<string>)host.GetType().GetMethod(method, Instance)!.Invoke(host, [id, 9])!;
    private static ActorSqliteTargetedIntake Store(IAsyncDisposable host) =>
        Assert.IsType<ActorSqliteTargetedIntake>(Get(host, "Store"));
    private static ActorSqlitePublicationExecutor<Reader> Worker(IAsyncDisposable host) =>
        Assert.IsType<ActorSqlitePublicationExecutor<Reader>>(Get(host, "Worker"));
    private static object Get(object owner, string name) => owner.GetType().GetProperty(name, Instance)!.GetValue(owner)!;
    private static void Set(object owner, string name, object value) => owner.GetType().GetProperty(name, Instance)!.SetValue(owner, value);
}
