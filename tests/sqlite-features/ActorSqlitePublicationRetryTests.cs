using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using DSharp.SpecializedExecutionFixture;
using Xunit;
using Reader = DSharp.SpecializedExecutionFixture.__DSharp_Interface_0;
using Request = DSharp.SpecializedExecutionFixture.__DSharp_Record_0;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqlitePublicationRetryTests
{
    private const string App = "publication-execution";
    private const string Target = "target-id";
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(7);
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);
    private static readonly ActorSqliteRetryPolicy Accepted = new(2, Delay, true);
    private static readonly ActorSqliteRetryPolicy Changed = new(3, TimeSpan.FromSeconds(19), true);

    [Fact]
    public async Task FrozenPolicyRetriesOnlyTheFailingGeneratedDeliveryAfterReopen()
    {
        using var file = CreateFile();
        Guid publication;
        await using (var initial = await Start(file))
        {
            var store = ConfiguredStore(file, Accepted);
            publication = Accept(store, RequestFor(initial, "retry", 9), "audit", "billing");
        }

        var replacement = ConfiguredStore(file, Changed);
        await using var reopened = await Start(file, reverse: true);
        var worker = Worker(reopened);
        var provider = Get(reopened, "Provider")!;
        var reads = Assert.IsType<List<int>>(Get(provider, "Reads"));
        Set(provider, "Read", (Func<int, Task<int>>)(value => reads.Count == 2
            ? Task.FromResult(value)
            : Task.FromException<int>(Transient())));
        Assert.Equal(publication, Accept(replacement, RequestFor(reopened, "retry", 9)));
        var deliveries = replacement.ExpandPendingPublications(2).Select(id => id.ToString("D")).ToArray();
        Assert.Equal(2, deliveries.Length);

        var now = Clock(file).GetUtcNow();
        var first = Exit(await worker.TryRunAsync(deliveries[0]), ActorSqliteExitDisposition.Rescheduled);
        Assert.Equal((now + Delay).UtcTicks, first.EligibleAtUtcTicks);
        Assert.Equal(deliveries[0], first.Work.InvocationId);
        Assert.Equal("audit", first.Work.SubscriptionId);
        Assert.Equal("first-id", first.Work.SelectedActorId);
        Assert.Equal(publication.ToString("D"), first.Work.PublicationId);
        Assert.Null(first.Work.ParentInvocationId);
        Assert.Equal("retry", first.Work.SubmissionId);
        Assert.Equal("transient_handle", Classification(first));
        var peer = Exit(await worker.TryRunAsync(deliveries[1]), ActorSqliteExitDisposition.Completed);
        Assert.Equal("billing", peer.Work.SubscriptionId);
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await worker.TryRunAsync(deliveries[0])).Status);
        Assert.Equal([9, 9], reads);

        Advance(file, now + Delay);
        var exhausted = Exit(await worker.TryRunAsync(deliveries[0]), ActorSqliteExitDisposition.Failed);
        Assert.Null(exhausted.EligibleAtUtcTicks);
        Assert.Equal(first.Work.InvocationId, exhausted.Work.InvocationId);
        Assert.Equal(first.Work.SelectedActorId, exhausted.Work.SelectedActorId);
        Assert.Equal(2, AttemptCount(file, deliveries[0]));
        Assert.Equal("transient_handle", Classification(exhausted));
        Assert.Equal([9, 9, 9], reads);
        Assert.Equal(0, provider.GetType().GetField("PredicateVisits", Instance)!.GetValue(provider));
        Assert.Equal(3, provider.GetType().GetField("Releases", Instance)!.GetValue(provider));
        Assert.Equal(publication.ToString("D"), await (Task<string>)Call(reopened, "Publish", "retry", 9)!);
        Assert.Empty(replacement.ExpandPendingPublications(2));
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await worker.TryRunAsync(deliveries[1])).Status);
    }

    [Fact]
    public async Task ExplicitExpiryUsesTheAcceptedBudgetAndLeavesOldIntentsUnconfigured()
    {
        using var file = CreateFile();
        string delivery, oldDelivery;
        await using (var initial = await Start(file))
        {
            var original = Assert.IsType<ActorSqliteTargetedIntake>(Get(initial, "Store"));
            Accept(original, RequestFor(initial, "old", 9), "audit");
            var configured = ConfiguredStore(file, Accepted);
            Accept(configured, RequestFor(initial, "expiring", 9), "audit");
            var expanded = configured.ExpandPendingPublications(2).Select(id => id.ToString("D")).ToArray();
            using var connection = ActorSqliteDatabase.OpenBound(PathOf(file), App);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT invocation_id FROM actor_invocation_retry_policies";
            delivery = Assert.IsType<string>(command.ExecuteScalar());
            oldDelivery = Assert.Single(expanded, id => id != delivery);
        }

        var replacement = ConfiguredStore(file, Changed);
        var ownership = replacement.OpenPublicationOwnership(Lease);
        var first = Assert.IsType<ActorSqliteClaim>(ownership.Claim(delivery)).Lease;
        var expires = new DateTimeOffset(first.UntilUtcTicks, TimeSpan.Zero);
        Advance(file, expires);
        await using var reopened = await Start(file);
        var worker = Worker(reopened);
        Set(Get(reopened, "Provider")!, "Read", (Func<int, Task<int>>)(_ => Task.FromException<int>(Transient())));
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await worker.TryRunAsync(delivery)).Status);
        Assert.True(ownership.RecoverExpired(first, TimeSpan.Zero));
        Assert.False(ownership.RecoverExpired(first, TimeSpan.Zero));
        Assert.Null(ownership.Renew(first));
        Assert.Null(replacement.OpenOwnership(Lease).ReadExit(first));
        var expiry = Assert.IsType<ActorSqliteAttemptExit>(ownership.ReadExit(first));
        Assert.Equal(ActorSqliteExitDisposition.Rescheduled, expiry.Disposition);
        Assert.Equal((expires + Delay).UtcTicks, expiry.EligibleAtUtcTicks);
        Assert.Equal("lease_expired", Classification(expiry));
        Assert.Null(ownership.Claim(delivery));
        var old = Exit(await worker.TryRunAsync(oldDelivery), ActorSqliteExitDisposition.Failed);
        Assert.Null(old.EligibleAtUtcTicks);

        Advance(file, expires + Delay);
        var terminal = Exit(await worker.TryRunAsync(delivery), ActorSqliteExitDisposition.Failed);
        Assert.Equal(2, AttemptCount(file, delivery));
        Assert.Equal(expiry.Work.SelectedActorId, terminal.Work.SelectedActorId);
        Assert.Null(terminal.EligibleAtUtcTicks);
        Assert.Equal(expiry.EligibleAtUtcTicks, ownership.ReadExit(first)!.EligibleAtUtcTicks);
    }

    [Fact]
    public async Task FailedAcceptanceRollsBackTheNewSnapshotAndSchema()
    {
        using var file = CreateFile();
        await using var initial = await Start(file);
        var request = RequestFor(initial, "rolled-back", 9);
        var publication = Guid.NewGuid();
        var rejecting = new ActorSqlitePublicationIntake(PathOf(file), App, beforeCommit: () => throw new IOException(),
            retryPolicies: Settings(Accepted));
        Assert.Throws<IOException>(() => Call(rejecting, "Accept", request, publication, SelectIntents("audit")));
        using (var connection = ActorSqliteDatabase.OpenBound(PathOf(file), App))
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT COUNT(*) FROM actor_publications";
            Assert.Equal(0L, command.ExecuteScalar());
            command.CommandText = "PRAGMA user_version";
            Assert.Equal((long)ActorSqliteOwnershipClock.SchemaVersion, Assert.IsType<long>(command.ExecuteScalar()));
        }
        Assert.Equal(publication, Receipt(Call(new ActorSqlitePublicationIntake(PathOf(file), App,
            retryPolicies: Settings(Changed)), "Accept", request, publication, SelectIntents("audit"))!));
        var expanded = Assert.Single(ConfiguredStore(file, Changed).ExpandPendingPublications(1));
        using var reopened = ActorSqliteDatabase.OpenBound(PathOf(file), App);
        using var policy = reopened.CreateCommand();
        policy.CommandText = "SELECT delay_ticks FROM actor_invocation_retry_policies WHERE invocation_id = $invocation";
        policy.Parameters.AddWithValue("$invocation", expanded.ToString("D"));
        Assert.Equal(Changed.Delay.Ticks, policy.ExecuteScalar());
    }

    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly Type Fixture = typeof(ActorSqlitePublicationExecutionTests);
    private static Type Core(string name) => typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;
    private static object New(Type type, params object?[] args) => Activator.CreateInstance(type, Instance, null, args, null)!;
    private static IDisposable CreateFile() => (IDisposable)New(Fixture.GetNestedType("StoreFile", BindingFlags.NonPublic)!);
    private static string PathOf(IDisposable file) => Assert.IsType<string>(Get(file, "Path"));
    private static TimeProvider Clock(IDisposable file) => Assert.IsAssignableFrom<TimeProvider>(Get(file, "Clock"));
    private static void Advance(IDisposable file, DateTimeOffset now) => Set(Clock(file), "Now", now);
    private static Exception Transient() => (Exception)New(Core("TransientActorExecutionException"));
    private static ActorSqlitePublicationExecutor<Reader> Worker(IAsyncDisposable host) =>
        Assert.IsType<ActorSqlitePublicationExecutor<Reader>>(Get(host, "Worker"));

    private static long AttemptCount(IDisposable file, string invocation)
    {
        using var connection = ActorSqliteDatabase.OpenBound(PathOf(file), App);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM actor_attempts WHERE invocation_id = $invocation";
        command.Parameters.AddWithValue("$invocation", invocation);
        return Assert.IsType<long>(command.ExecuteScalar());
    }

    private static async Task<IAsyncDisposable> Start(IDisposable file, bool reverse = false)
    {
        var start = (Task)Fixture.GetMethod("Start", Static)!.Invoke(null, [file, reverse, false, "request-v1"])!;
        await start;
        return Assert.IsAssignableFrom<IAsyncDisposable>(Get(start, "Result"));
    }

    private static Dictionary<string, ActorSqliteRetryPolicy> Settings(ActorSqliteRetryPolicy policy) => new() { [Target] = policy };

    private static ActorSqliteTargetedIntake ConfiguredStore(IDisposable file, ActorSqliteRetryPolicy policy)
    {
        var store = new ActorSqliteTargetedIntake(PathOf(file), App, TimeSpan.FromDays(1), Clock(file), retryPolicies: Settings(policy));
        store.ValidateReady(App, new HashSet<string> { Target });
        return store;
    }

    private static object RequestFor(IAsyncDisposable host, string id, int amount)
    {
        var codec = Get(host, "Input")!;
        var payload = Call(codec, "Encode", new Request(amount));
        var metadata = Get(Get(codec, "Metadata")!, "Bytes");
        return New(Core("PublicationRequest"), App, id, payload, metadata, Array.Empty<byte>());
    }

    private static Guid Accept(ActorSqliteTargetedIntake store, object request, params string[] subscriptions) =>
        Receipt(Call(store, "AcceptPublication", request, SelectIntents(subscriptions))!);

    private static Guid Receipt(object result) =>
        Assert.IsType<Guid>(Get(Get(result, "Record")!, "PublicationId"));

    private static object SelectIntents(params string[] subscriptions) =>
        typeof(ActorSqlitePublicationRetryTests).GetMethod(nameof(Selector), Static)!
            .MakeGenericMethod(Core("PublicationIntent")).Invoke(null, [subscriptions])!;

    private static Func<T[]> Selector<T>(string[] subscriptions) => () =>
        subscriptions.Length != 0
            ? subscriptions.Select(id => (T)New(typeof(T), id, Target, "first-id")).ToArray()
            : throw new InvalidOperationException("A retained request must not select subscriptions again.");

    private static ActorSqliteAttemptExit Exit(ActorSqliteExecutionResult result, ActorSqliteExitDisposition expected)
    {
        Assert.Equal(ActorSqliteExecutionStatus.Exited, result.Status);
        var exit = Assert.IsType<ActorSqliteAttemptExit>(result.Exit);
        Assert.Equal(expected, exit.Disposition);
        return exit;
    }

    private static object? Classification(ActorSqliteAttemptExit exit) =>
        Get(Get(Get(exit, "Fault")!, "Primary")!, "Classification");

    private static object? Get(object owner, string name) => owner.GetType().GetProperty(name, Instance)!.GetValue(owner);
    private static void Set(object owner, string name, object value) => owner.GetType().GetProperty(name, Instance)!.SetValue(owner, value);
    private static object? Call(object owner, string name, params object?[] args)
    {
        try { return owner.GetType().GetMethod(name, Instance)!.Invoke(owner, args); }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }
}
