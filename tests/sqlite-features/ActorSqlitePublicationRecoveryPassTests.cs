using System.Reflection;
using DSharp.Runtime.Sqlite;
using Xunit;
using Reader = DSharp.SpecializedExecutionFixture.__DSharp_Interface_0;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqlitePublicationRecoveryPassTests
{
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(7);
    private static readonly ActorSqliteRetryPolicy AcceptedPolicy = new(2, Delay, true);

    [Fact]
    public async Task ReopenedPassRecoversTheExpiredDeliveryAndRunsItsPendingPeer()
    {
        using var file = Fixture<IDisposable>("CreateFile");
        var clock = Fixture<TimeProvider>("Clock", file);
        var configured = Fixture<ActorSqliteTargetedIntake>("ConfiguredStore", file, AcceptedPolicy);
        var owner = configured.OpenPublicationOwnership(Lease);
        ActorSqliteLease old;
        string receipt;
        await using (var initial = await Start(file))
        {
            receipt = Accept(configured, initial, "restart", "audit", "billing");
            old = ClaimFirst(configured);
        }

        var expires = new DateTimeOffset(old.UntilUtcTicks, TimeSpan.Zero);
        Advance(file, expires);
        await using var reopened = await Start(file, reverse: true);
        var worker = Worker(reopened);
        var restarted = Assert.IsType<ActorSqlitePublicationRecoveryPass>(await worker.RunRecoveryPassAsync(1, 1, 1));

        Assert.Equal(old.InvocationId, Assert.Single(restarted.RecoveredInvocations));
        var remaining = Assert.Single(restarted.Processed.ExpandedInvocations).ToString("D");
        Assert.NotEqual(old.InvocationId, remaining);
        var peer = Completed(Assert.Single(restarted.Processed.Attempts), receipt);
        Assert.Equal(remaining, peer.Work.InvocationId);
        Assert.Equal("billing", peer.Work.SubscriptionId);
        Assert.Null(peer.Work.ParentInvocationId);
        Assert.Null(peer.Work.ParentAttemptId);

        var expiry = Assert.IsType<ActorSqliteAttemptExit>(owner.ReadExit(old));
        Assert.Equal(ActorSqliteExitDisposition.Rescheduled, expiry.Disposition);
        Assert.Equal("audit", expiry.Work.SubscriptionId);
        Assert.Equal("first-id", expiry.Work.SelectedActorId);
        Assert.Equal((expires + Delay).UtcTicks, expiry.EligibleAtUtcTicks);
        Assert.Null(owner.Renew(old));

        Advance(file, expires + Delay - TimeSpan.FromTicks(1));
        AssertIdle(await worker.RunRecoveryPassAsync(1, 1, 2));
        Advance(file, expires + Delay);
        var retried = Assert.IsType<ActorSqlitePublicationRecoveryPass>(await worker.RunRecoveryPassAsync(1, 1, 2));
        Assert.Empty(retried.RecoveredInvocations);
        Assert.Empty(retried.Processed.ExpandedInvocations);
        var result = Completed(Assert.Single(retried.Processed.Attempts), receipt);
        Assert.Equal(old.InvocationId, result.Work.InvocationId);
        Assert.Equal(expiry.Work.SubscriptionId, result.Work.SubscriptionId);
        Assert.Equal(expiry.Work.SelectedActorId, result.Work.SelectedActorId);
        Assert.Equal(2L, Fixture<long>("AttemptCount", file, old.InvocationId));
        Assert.Equal(1L, Fixture<long>("AttemptCount", file, remaining));
        Assert.Equal(expires + Delay, clock.GetUtcNow());
        AssertIdle(await worker.RunRecoveryPassAsync(1, 1, 2));
    }

    [Fact]
    public async Task InvalidCancelledAndUnadmittedPassesLeaveExpiredAndPendingWorkUntouched()
    {
        using var file = Fixture<IDisposable>("CreateFile");
        var configured = Fixture<ActorSqliteTargetedIntake>("ConfiguredStore", file, AcceptedPolicy);
        ActorSqlitePublicationExecutor<Reader> stopped;
        ActorSqliteLease expired;
        await using (var initial = await Start(file))
        {
            Accept(configured, initial, "unadmitted", "audit", "billing");
            expired = ClaimFirst(configured);
            stopped = Worker(initial);
        }
        Advance(file, new DateTimeOffset(expired.UntilUtcTicks, TimeSpan.Zero));

        Assert.Null(await stopped.RunRecoveryPassAsync(1, 1, 1));
        await using var reopened = await Start(file);
        var ready = Worker(reopened);
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = ready.RunRecoveryPassAsync(0, 1, 1); });
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = ready.RunRecoveryPassAsync(1, 0, 1); });
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = ready.RunRecoveryPassAsync(1, 1, -1); });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => { _ = ready.RunRecoveryPassAsync(1, 1, 1, cancellation.Token); });

        var mismatched = Assert.IsType<ActorSqlitePublicationExecutor<Reader>>(Activator.CreateInstance(
            typeof(ActorSqlitePublicationExecutor<Reader>), Instance, binder: null,
            [Property(reopened, "Binding"), configured, Lease], culture: null));
        Assert.Null(await mismatched.RunRecoveryPassAsync(1, 1, 1));
        var owner = configured.OpenPublicationOwnership(Lease);
        Assert.Equal(expired, owner.ObserveRunning(expired.InvocationId));
        Assert.Null(owner.ReadExit(expired));
        Assert.Empty(owner.ReadEligibleInvocations(2));

        var accepted = Assert.IsType<ActorSqlitePublicationRecoveryPass>(await ready.RunRecoveryPassAsync(1, 1, 1));
        Assert.Equal(expired.InvocationId, Assert.Single(accepted.RecoveredInvocations));
        var peer = Assert.Single(accepted.Processed.ExpandedInvocations).ToString("D");
        Assert.Equal(peer, Assert.Single(accepted.Processed.Attempts).InvocationId);
    }

    private static ActorSqliteAttemptExit Completed(ActorSqlitePublicationAttempt attempt, string receipt)
    {
        Assert.Equal(ActorSqliteExecutionStatus.Exited, attempt.Result.Status);
        var exit = Assert.IsType<ActorSqliteAttemptExit>(attempt.Result.Exit);
        Assert.Equal(ActorSqliteExitDisposition.Completed, exit.Disposition);
        Assert.Equal(receipt, exit.Work.PublicationId);
        return exit;
    }

    private static void AssertIdle(ActorSqlitePublicationRecoveryPass? result)
    {
        var pass = Assert.IsType<ActorSqlitePublicationRecoveryPass>(result);
        Assert.Empty(pass.RecoveredInvocations);
        Assert.Empty(pass.Processed.ExpandedInvocations);
        Assert.Empty(pass.Processed.Attempts);
    }

    private static ActorSqliteLease ClaimFirst(ActorSqliteTargetedIntake store)
    {
        var id = Assert.Single(store.ExpandPendingPublications(1)).ToString("D");
        return Assert.IsType<ActorSqliteClaim>(store.OpenPublicationOwnership(Lease).Claim(id)).Lease;
    }

    // Share the generated host and frozen-policy setup without editing existing fixtures.
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

    private static object? InvokeFixture(string name, params object?[] args) =>
        typeof(ActorSqlitePublicationRetryTests).GetMethod(name, PrivateStatic)!.Invoke(null, args);

    private static T Fixture<T>(string name, params object?[] args) =>
        Assert.IsAssignableFrom<T>(InvokeFixture(name, args));

    private static Task<IAsyncDisposable> Start(IDisposable file, bool reverse = false) =>
        Fixture<Task<IAsyncDisposable>>("Start", file, reverse);

    private static string Accept(ActorSqliteTargetedIntake configured, IAsyncDisposable host, string submission,
        params string[] subscriptions) => Fixture<Guid>("Accept", configured,
            Fixture<object>("RequestFor", host, submission, 9), subscriptions).ToString("D");

    private static void Advance(IDisposable file, DateTimeOffset now) => InvokeFixture("Advance", file, now);

    private static ActorSqlitePublicationExecutor<Reader> Worker(IAsyncDisposable host) => Fixture<ActorSqlitePublicationExecutor<Reader>>("Worker", host);

    private static object Property(object owner, string name) => owner.GetType().GetProperty(name, Instance)!.GetValue(owner)!;
}
