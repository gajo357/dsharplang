using System.Reflection;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqlitePublicationExpiryBatchTests
{
    private const string App = "publication-expiry-batch";
    private const string Target = "recipient";
    private const string Pinned = "pinned-recipient";
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(7);
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(20);
    private static readonly byte[] Contract = [1, 2];
    private static readonly byte[] Payload = [3, 4];

    [Fact]
    public void ReopenedBatchRecoversOnlyExpiredPublicationOwnersAndKeepsTheFrozenRetry()
    {
        using var file = new BoundFile();
        var publication = file.Accept("audit", "billing", "shipping");
        var deliveries = file.Open().ExpandPendingPublications(3).Select(id => id.ToString("D")).ToArray();
        Assert.Equal(3, deliveries.Length);
        var targetedOwner = file.Open().OpenOwnership(Lease);
        var targeted = Assert.IsType<ActorSqliteClaim>(targetedOwner.Claim(file.AcceptTargeted())).Lease;
        var old = file.Owner();
        var expired = Claim(old, deliveries[0]);
        var peer = Claim(old, deliveries[1]);
        var live = Claim(old, deliveries[2]);
        file.Clock.Now += TimeSpan.FromSeconds(3);
        var renewed = Assert.IsType<ActorSqliteLease>(old.Renew(live));
        file.Clock.Now = Instant(expired.UntilUtcTicks);

        var reopened = file.Owner();
        Assert.Throws<ArgumentOutOfRangeException>(() => reopened.RecoverExpiredBatch(0));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => reopened.RecoverExpiredBatch(2, cancelled.Token));
        Assert.All(new[] { expired, peer }, observed => Assert.Equal(observed, reopened.ObserveRunning(observed.InvocationId)));

        var recoveryOrder = new[] { expired, peer }.OrderBy(lease => lease.InvocationId, StringComparer.Ordinal).ToArray();
        Assert.Equal(recoveryOrder[0].InvocationId, Assert.Single(reopened.RecoverExpiredBatch(1)));
        Assert.Equal(recoveryOrder[1], reopened.ObserveRunning(recoveryOrder[1].InvocationId));
        Assert.Equal(recoveryOrder[1].InvocationId, Assert.Single(file.Owner().RecoverExpiredBatch(10)));
        Assert.Empty(reopened.RecoverExpiredBatch(10));

        var exit = AssertRescheduled(reopened, expired, publication);
        AssertRescheduled(reopened, peer, publication);
        Assert.Equal(targeted, targetedOwner.ObserveRunning(targeted.InvocationId));
        Assert.Equal(renewed, reopened.ObserveRunning(live.InvocationId));
        Assert.False(reopened.RecoverExpired(expired));
        Assert.Null(reopened.Renew(expired));
        Assert.Null(reopened.Claim(expired.InvocationId));
        Assert.Null(targetedOwner.ReadExit(expired));
        file.Clock.Now = Instant(exit.EligibleAtUtcTicks!.Value);
        var retry = Assert.IsType<ActorSqliteClaim>(reopened.Claim(expired.InvocationId));
        Assert.NotEqual(expired.AttemptId, retry.Lease.AttemptId);
        Assert.NotEqual(expired.Token, retry.Lease.Token);
        Assert.Equal(Pinned, retry.Work.SelectedActorId);
        Assert.False(old.RecoverExpired(expired));
    }

    [Fact]
    public async Task CompetingBatchesRecoverEachExpiredAttemptOnce()
    {
        using var file = new BoundFile();
        file.Accept("audit", "billing");
        var store = file.Open();
        var owner = file.Owner();
        var leases = store.ExpandPendingPublications(2).Select(id => Claim(owner, id.ToString("D"))).ToArray();
        Assert.Equal(2, leases.Length);
        file.Clock.Now = Instant(leases[0].UntilUtcTicks);
        using var ready = new Barrier(2);

        Task<IReadOnlyList<string>> Recover() => Task.Run(() =>
        {
            var reopened = file.Owner();
            Assert.True(ready.SignalAndWait(TestTimeout));
            return reopened.RecoverExpiredBatch(2);
        });

        var results = await Task.WhenAll(Recover(), Recover()).WaitAsync(TestTimeout);
        Assert.Equal(leases.Select(lease => lease.InvocationId).Order(), results.SelectMany(batch => batch).Order());
        Assert.Equal(2L, file.ExitCount());
        Assert.Empty(owner.RecoverExpiredBatch(2));
    }

    [Fact]
    public void LostExpiryAcknowledgementIsConfirmedAndCancellationLeavesTheNextLease()
    {
        using var file = new BoundFile();
        var publication = file.Accept("audit", "billing");
        var owner = file.Owner();
        var leases = file.Open().ExpandPendingPublications(2).Select(id => Claim(owner, id.ToString("D")))
            .OrderBy(lease => lease.InvocationId, StringComparer.Ordinal).ToArray();
        Assert.Equal(2, leases.Length);
        file.Clock.Now = Instant(leases[0].UntilUtcTicks);
        using var cancel = new CancellationTokenSource();
        var commits = 0;
        var losingAck = file.Owner(afterOutcomeCommit: () =>
        {
            commits++;
            cancel.Cancel();
            throw new IOException("fixture lost the expiry acknowledgement");
        });

        Assert.Throws<OperationCanceledException>(() => losingAck.RecoverExpiredBatch(2, cancel.Token));
        Assert.Equal(1, commits);
        var reopened = file.Owner();
        AssertRescheduled(reopened, leases[0], publication);
        Assert.Equal(leases[1], reopened.ObserveRunning(leases[1].InvocationId));
        Assert.Null(reopened.ReadExit(leases[1]));

        Assert.Equal(leases[1].InvocationId, Assert.Single(losingAck.RecoverExpiredBatch(1)));
        Assert.Equal(2, commits);
        AssertRescheduled(reopened, leases[1], publication);
        Assert.Equal(2L, file.ExitCount());
        Assert.Empty(reopened.RecoverExpiredBatch(2));
    }

    private static ActorSqliteAttemptExit AssertRescheduled(ActorSqlitePublicationOwnership owner,
        ActorSqliteLease lease, Guid publication)
    {
        var exit = Assert.IsType<ActorSqliteAttemptExit>(owner.ReadExit(lease));
        Assert.Equal(ActorSqliteExitDisposition.Rescheduled, exit.Disposition);
        Assert.Equal(lease.UntilUtcTicks + Delay.Ticks, exit.EligibleAtUtcTicks);
        Assert.Equal(publication.ToString("D"), exit.Work.PublicationId);
        Assert.Equal(Pinned, exit.Work.SelectedActorId);
        return exit;
    }

    private static ActorSqliteLease Claim(ActorSqlitePublicationOwnership owner, string id) =>
        Assert.IsType<ActorSqliteClaim>(owner.Claim(id)).Lease;

    private static DateTimeOffset Instant(long ticks) => new(ticks, TimeSpan.Zero);

    private sealed class ManualClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class BoundFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-pub-expiry-");
        private string Database => Path.Combine(directory.FullName, "actors.db");
        internal ManualClock Clock { get; } = new();

        internal BoundFile() => ActorSqliteDatabase.OpenAndBind(Database, App).Dispose();

        internal ActorSqliteTargetedIntake Open() => new(Database, App, TimeSpan.FromDays(1), Clock);

        internal ActorSqlitePublicationOwnership Owner(Action? afterOutcomeCommit = null) =>
            new(Database, App, Lease, Clock, afterOutcomeCommit: afterOutcomeCommit);

        internal Guid Accept(params string[] subscriptions)
        {
            // Use the real intake without widening the internal core API.
            var request = Activator.CreateInstance(Core("PublicationRequest"), App, "publication", Payload, Contract,
                Array.Empty<byte>());
            var intentType = Core("PublicationIntent");
            var intents = Array.CreateInstance(intentType, subscriptions.Length);
            for (var index = 0; index < subscriptions.Length; index++)
                intents.SetValue(Activator.CreateInstance(intentType, subscriptions[index], Target, Pinned), index);
            var select = typeof(BoundFile).GetMethod(nameof(Freeze), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(intentType).Invoke(null, [intents]);
            var intake = new ActorSqliteTargetedIntake(Database, App, TimeSpan.FromDays(1), Clock,
                retryPolicies: new Dictionary<string, ActorSqliteRetryPolicy> { [Target] = new(2, Delay, true) });
            var result = typeof(ActorSqliteTargetedIntake).GetMethod("AcceptPublication")!.Invoke(intake, [request, select])!;
            Assert.Equal("Created", result.GetType().GetProperty("Kind")!.GetValue(result)!.ToString());
            var record = result.GetType().GetProperty("Record")!.GetValue(result)!;
            return Assert.IsType<Guid>(record.GetType().GetProperty("PublicationId")!.GetValue(record));
        }

        internal string AcceptTargeted()
        {
            var request = Activator.CreateInstance(Core("TargetedRequest"), App, "targeted",
                Enum.Parse(Core("TargetedOperation"), "Dispatch"), Target, Payload, Contract,
                Array.Empty<byte>(), null, null);
            Func<string?> select = static () => Pinned;
            var accepted = typeof(ActorSqliteTargetedIntake).GetMethod("Accept")!.Invoke(Open(), [request, select, null]);
            return Assert.IsType<Guid>(accepted).ToString("D");
        }

        internal long ExitCount()
        {
            using var connection = ActorSqliteDatabase.OpenBound(Database, App);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM actor_attempt_exits";
            return Assert.IsType<long>(command.ExecuteScalar());
        }

        private static Type Core(string name) => typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;
        private static Func<T[]> Freeze<T>(T[] intents) => () => intents;

        public void Dispose() => directory.Delete(recursive: true);
    }
}
