using System.Diagnostics;
using System.Reflection;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqlitePublicationOwnershipTests
{
    private const string App = "publication-ownership";
    private const string ChildDirectory = "DSHARP_SQLITE_PUBLICATION_OWNERSHIP_CHILD_DIRECTORY";
    private static readonly Assembly Core = typeof(IActorDispatcher).Assembly;
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan LeasePeriod = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(25);
    private static readonly Guid Publication = Guid.Parse("f4a07bb0-1bf3-404f-abe1-45bd47c96a10");
    private static readonly byte[] Contract = [1, 2];
    private static readonly byte[] Payload = [3, 4];

    [Fact]
    public async Task CompetingOwnersClaimOneDeliveryWhileItsPeerRemainsIndependent()
    {
        using var file = new BoundFile();
        var clock = new Clock();
        var store = Open(file.Database, clock);
        var (audit, send) = AcceptAndExpand(file.Database, clock);
        var first = store.OpenPublicationOwnership(LeasePeriod);
        var second = Open(file.Database, clock).OpenPublicationOwnership(LeasePeriod);
        using var barrier = new Barrier(2);
        Task<ActorSqliteClaim?> Compete(ActorSqlitePublicationOwnership owner) => Task.Run(() =>
        {
            Assert.True(barrier.SignalAndWait(Deadline));
            return owner.Claim(audit);
        });

        var claims = await Task.WhenAll(Compete(first), Compete(second)).WaitAsync(Deadline);
        var winner = Assert.Single(claims.OfType<ActorSqliteClaim>());
        Assert.Single(claims, claim => claim is null);
        AssertFrozen(winner.Work, audit, "audit");
        Assert.Equal(winner.Lease, second.ObserveRunning(audit));
        Assert.Equal(Start.Add(LeasePeriod).UtcTicks, winner.Lease.UntilUtcTicks);

        var peer = Assert.IsType<ActorSqliteClaim>(second.Claim(send));
        AssertFrozen(peer.Work, send, "send");
        Assert.Equal(winner.Lease, first.ObserveRunning(audit));
        Assert.Equal(2L, AttemptCount(file.Database));
    }

    [Fact]
    public void TheOwnershipEntriesRejectWorkAndLeasesFromTheOtherSource()
    {
        using var file = new BoundFile();
        var clock = new Clock();
        var store = Open(file.Database, clock);
        var (audit, _) = AcceptAndExpand(file.Database, clock);
        var targetedId = AcceptTargeted(store);
        var targeted = store.OpenOwnership(LeasePeriod);
        var deliveries = store.OpenPublicationOwnership(LeasePeriod);

        Assert.Null(deliveries.Claim(targetedId));
        Assert.Null(targeted.Claim(audit));
        Assert.Null(deliveries.Claim(Guid.NewGuid().ToString("D")));
        Assert.Equal(0L, AttemptCount(file.Database));

        var targetedLease = Assert.IsType<ActorSqliteClaim>(targeted.Claim(targetedId)).Lease;
        var deliveryLease = Assert.IsType<ActorSqliteClaim>(deliveries.Claim(audit)).Lease;
        clock.Now = Start.AddSeconds(1);
        Assert.Null(targeted.ObserveRunning(audit));
        Assert.Null(deliveries.ObserveRunning(targetedId));
        Assert.Null(targeted.Renew(deliveryLease));
        Assert.Null(deliveries.Renew(targetedLease));
        Assert.Null(targeted.ReconcileClaim(new(deliveryLease, new IOException())));
        Assert.Null(deliveries.ReconcileClaim(new(targetedLease, new IOException())));
        clock.Now = Start.Add(LeasePeriod);
        Assert.False(targeted.RecoverExpired(deliveryLease, TimeSpan.Zero));
        Assert.False(deliveries.RecoverExpired(targetedLease, TimeSpan.Zero));
        Assert.Equal(targetedLease, targeted.ObserveRunning(targetedId));
        Assert.Equal(deliveryLease, deliveries.ObserveRunning(audit));
        Assert.Equal(2L, AttemptCount(file.Database));
    }

    [Fact]
    public void AcknowledgementLossReconcilesOnlyTheCommittedDeliveryLease()
    {
        using var file = new BoundFile();
        var clock = new Clock();
        var (audit, _) = AcceptAndExpand(file.Database, clock);
        var writer = new ActorSqlitePublicationOwnership(file.Database, App, LeasePeriod, clock,
            afterClaimCommit: () => throw new IOException("The caller lost the claim response."));
        var lost = Assert.Throws<ActorSqliteClaimUncertainException>(() => writer.Claim(audit));

        var reopened = Open(file.Database, clock).OpenPublicationOwnership(LeasePeriod);
        Assert.Null(reopened.Claim(audit));
        var retained = Assert.IsType<ActorSqliteClaim>(reopened.ReconcileClaim(lost));
        Assert.Equal(lost.Candidate, retained.Lease);
        AssertFrozen(retained.Work, audit, "audit");
        clock.Now = Start.Add(LeasePeriod);
        Assert.Null(reopened.ReconcileClaim(lost));
        Assert.Equal(1L, AttemptCount(file.Database));
    }

    [Fact]
    public void ADeadClaimantCanBeReplacedWithoutChangingTheFrozenDelivery()
    {
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } childDirectory)
        {
            var database = Path.Combine(childDirectory, "actors.db");
            using (ActorSqliteDatabase.OpenAndBind(database, App)) { }
            var childClock = new Clock();
            var (childAudit, childSend) = AcceptAndExpand(database, childClock);
            File.WriteAllLines(Path.Combine(childDirectory, "deliveries"), [childAudit, childSend]);
            using var never = new ManualResetEventSlim();
            var writer = new ActorSqlitePublicationOwnership(database, App, LeasePeriod, childClock, () =>
            {
                File.WriteAllText(Path.Combine(childDirectory, "committed"), "ready");
                Assert.False(never.Wait(Deadline));
            });
            writer.Claim(childAudit);
            throw new InvalidOperationException("The writer must be stopped before returning its claim.");
        }

        using var file = new BoundFile(bind: false);
        KillWriterAfterCommit(file.DirectoryPath);
        var invocations = File.ReadAllLines(Path.Combine(file.DirectoryPath, "deliveries"));
        var clock = new Clock();
        var reopened = Open(file.Database, clock).OpenPublicationOwnership(LeasePeriod);
        var original = Assert.IsType<ActorSqliteLease>(reopened.ObserveRunning(invocations[0]));
        Assert.Null(reopened.Claim(invocations[0]));
        Assert.Null(reopened.ObserveRunning(invocations[1]));
        Assert.Equal(1L, AttemptCount(file.Database));

        clock.Now = Start.AddSeconds(3);
        var renewed = Assert.IsType<ActorSqliteLease>(reopened.Renew(original));
        Assert.Equal(clock.Now.Add(LeasePeriod).UtcTicks, renewed.UntilUtcTicks);
        clock.Now = Start.Add(LeasePeriod);
        Assert.False(reopened.RecoverExpired(original, TimeSpan.Zero));
        Assert.Equal(renewed, reopened.ObserveRunning(invocations[0]));

        clock.Now = new DateTimeOffset(renewed.UntilUtcTicks, TimeSpan.Zero);
        var delay = TimeSpan.FromSeconds(2);
        Assert.True(reopened.RecoverExpired(renewed, delay));
        Assert.Null(reopened.Claim(invocations[0]));
        Assert.Null(reopened.ObserveRunning(invocations[1]));
        clock.Now += delay;

        var retry = Assert.IsType<ActorSqliteClaim>(reopened.Claim(invocations[0]));
        AssertFrozen(retry.Work, invocations[0], "audit");
        Assert.NotEqual(renewed.Token, retry.Lease.Token);
        Assert.NotEqual(renewed.AttemptId, retry.Lease.AttemptId);
        Assert.Null(reopened.Renew(renewed));
        Assert.False(reopened.RecoverExpired(renewed, TimeSpan.Zero));
        Assert.Null(reopened.ReconcileClaim(new(renewed, new IOException())));
        Assert.Equal(retry.Lease, reopened.ObserveRunning(invocations[0]));
        Assert.Equal(2L, AttemptCount(file.Database));
        AssertFrozen(Assert.IsType<ActorSqliteClaim>(reopened.Claim(invocations[1])).Work, invocations[1], "send");
    }

    private static ActorSqliteTargetedIntake Open(string database, Clock clock) =>
        new(database, App, TimeSpan.FromDays(1), clock);

    private static (string Audit, string Send) AcceptAndExpand(string database, Clock clock)
    {
        var requestType = Core.GetType("DSharp.Runtime.PublicationRequest", throwOnError: true)!;
        var intentType = Core.GetType("DSharp.Runtime.PublicationIntent", throwOnError: true)!;
        var request = Activator.CreateInstance(requestType, App, "accepted-publication", Payload, Contract, Array.Empty<byte>());
        var intents = Array.CreateInstance(intentType, 2);
        intents.SetValue(Activator.CreateInstance(intentType, "audit", "audit-target", "audit-pinned"), 0);
        intents.SetValue(Activator.CreateInstance(intentType, "send", "send-target", "send-pinned"), 1);
        var select = typeof(ActorSqlitePublicationOwnershipTests).GetMethod(nameof(Freeze), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(intentType).Invoke(null, [intents]);
        var intake = new ActorSqlitePublicationIntake(database, App);
        var outcome = typeof(ActorSqlitePublicationIntake).GetMethod("Accept", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(intake, [request, Publication, select]);
        Assert.Equal("Created", outcome!.GetType().GetProperty("Kind")!.GetValue(outcome)!.ToString());

        var deliveries = Open(database, clock).ExpandPendingPublications(2);
        Assert.Equal(2, deliveries.Count);
        return (deliveries[0].ToString("D"), deliveries[1].ToString("D"));
    }

    private static Func<T[]> Freeze<T>(T[] intents) => () => intents;

    private static string AcceptTargeted(ActorSqliteTargetedIntake intake)
    {
        var operation = Enum.Parse(Core.GetType("DSharp.Runtime.TargetedOperation", throwOnError: true)!, "Dispatch");
        var request = Activator.CreateInstance(Core.GetType("DSharp.Runtime.TargetedRequest", throwOnError: true)!,
            App, "targeted-submission", operation, "audit-target", Payload, Contract, Array.Empty<byte>(), null, null);
        Func<string?> select = static () => "audit-pinned";
        var accepted = typeof(ActorSqliteTargetedIntake).GetMethod("Accept")!.Invoke(intake, [request, select, null]);
        return Assert.IsType<Guid>(accepted).ToString("D");
    }

    private static void AssertFrozen(ActorSqlitePinnedWork work, string invocation, string subscription)
    {
        Assert.Equal(invocation, work.InvocationId);
        Assert.Equal("accepted-publication", work.SubmissionId);
        Assert.Equal(Publication.ToString("D"), work.PublicationId);
        Assert.Equal(subscription, work.SubscriptionId);
        Assert.Equal(subscription + "-target", work.RequestedActorId);
        Assert.Equal(subscription + "-pinned", work.SelectedActorId);
        Assert.Equal(Contract, work.Contract);
        Assert.Equal(Payload, work.Payload);
        Assert.Equal("dispatch", work.Operation);
        Assert.Null(work.TargetKey);
        Assert.Null(work.ParentInvocationId);
        Assert.Null(work.ParentAttemptId);
    }

    private static long AttemptCount(string database)
    {
        using var connection = ActorSqliteDatabase.OpenBound(database, App);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM actor_attempts";
        return Assert.IsType<long>(command.ExecuteScalar());
    }

    private static void KillWriterAfterCommit(string directory)
    {
        var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        info.ArgumentList.Add("vstest");
        info.ArgumentList.Add(typeof(ActorSqlitePublicationOwnershipTests).Assembly.Location);
        info.ArgumentList.Add($"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqlitePublicationOwnershipTests).FullName}.{nameof(ADeadClaimantCanBeReplacedWithoutChangingTheFrozenDelivery)}");
        info.Environment[ChildDirectory] = directory;
        using var child = Process.Start(info)!;
        var stdout = child.StandardOutput.ReadToEndAsync();
        var stderr = child.StandardError.ReadToEndAsync();
        var marker = Path.Combine(directory, "committed");
        try { SpinWait.SpinUntil(() => File.Exists(marker) || child.HasExited, Deadline); }
        finally
        {
            if (!child.HasExited) child.Kill(entireProcessTree: true);
            child.WaitForExit();
        }
        Assert.True(File.Exists(marker), stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
    }

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = Start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class BoundFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-delivery-ownership-");
        internal string DirectoryPath => directory.FullName;
        internal string Database => Path.Combine(DirectoryPath, "actors.db");

        internal BoundFile(bool bind = true)
        {
            if (bind) ActorSqliteDatabase.OpenAndBind(Database, App).Dispose();
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
