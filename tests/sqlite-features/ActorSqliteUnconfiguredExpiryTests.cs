using System.Reflection;
using DSharp.Runtime.Sqlite;
using Xunit;
using Worker = DSharp.Runtime.Sqlite.ActorSqliteTargetedExecutor<DSharp.Generated.__DSharp_Interface_0,
    DSharp.Generated.__DSharp_Record_0,
    DSharp.Generated.__DSharp_Union_3<DSharp.Generated.__DSharp_Record_1, DSharp.Generated.__DSharp_Record_2>>;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteUnconfiguredExpiryTests
{
    private const string App = "durable-generated";
    private const string Target = "worker";
    private const string Selected = "worker-default-v1";
    private const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExpiryWithoutAcceptedPolicyRetainsAFaultWithoutStartingAnotherAttempt(bool configureAfterAdmission)
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-unconfigured-expiry-");
        try
        {
            var path = Path.Combine(directory.FullName, "actors.db");
            using (ActorSqliteDatabase.OpenAndBind(path, App)) { }
            var clock = new Clock();
            var intake = new ActorSqliteTargetedIntake(path, App, TimeSpan.FromDays(1), clock);
            ActorSqliteLease expired;
            await using (var initial = await StartHost(intake))
            {
                var invocation = await (Task<string>)InvokeFixture("Submit", initial, "expiring", 7);
                expired = Assert.IsType<ActorSqliteClaim>(intake.OpenOwnership(Lease).Claim(invocation)).Lease;
            }

            var currentPolicies = configureAfterAdmission ? new Dictionary<string, ActorSqliteRetryPolicy>
            {
                [Target] = new(3, TimeSpan.FromSeconds(5), RetryEffects: true)
            } : null;
            var reopened = new ActorSqliteTargetedIntake(path, App, TimeSpan.FromDays(1), clock, retryPolicies: currentPolicies);
            await using var replacement = await StartHost(reopened);
            var worker = Assert.IsType<Worker>(Property(replacement, "Worker"));
            var ownership = reopened.OpenOwnership(Lease);
            var id = expired.InvocationId;

            clock.Ticks = expired.UntilUtcTicks - 1;
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await worker.TryRunAsync(id)).Status);
            Assert.Equal(expired, ownership.ObserveRunning(id));
            Assert.Null(ownership.ReadExit(expired));

            clock.Ticks = expired.UntilUtcTicks;
            var recovery = await worker.TryRunAsync(id);
            Assert.Equal(ActorSqliteExecutionStatus.Exited, recovery.Status);
            var exit = Assert.IsType<ActorSqliteAttemptExit>(recovery.Exit);
            Assert.Equal(ActorSqliteExitDisposition.Failed, exit.Disposition);
            Assert.Equal(id, exit.Work.InvocationId);
            Assert.Equal(Target, exit.Work.RequestedActorId);
            Assert.Equal(Selected, exit.Work.SelectedActorId);
            Assert.Null(exit.EligibleAtUtcTicks);
            Assert.Null(Property(exit, "Completion"));
            Assert.Null(ownership.ObserveRunning(id));

            var retained = Assert.IsType<ActorSqliteAttemptExit>(reopened.OpenOwnership(Lease).ReadExit(expired));
            var fault = Property(retained, "Fault")!;
            var primary = Property(fault, "Primary")!;
            Assert.Equal("lease_expired", Property(primary, "Classification"));
            Assert.Empty(Assert.IsType<byte[]>(Property(primary, "Diagnostic")));
            Assert.Equal(exit.Disposition, retained.Disposition);
            Assert.Null(ownership.ReadExit(expired with { Token = "other-token" }));
            Assert.False(ownership.RecoverExpired(expired, TimeSpan.Zero));

            clock.Ticks += TimeSpan.FromMinutes(1).Ticks;
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await worker.TryRunAsync(id)).Status);
            using var database = ActorSqliteDatabase.OpenBound(path, App);
            using var count = database.CreateCommand();
            count.CommandText = "SELECT COUNT(*) FROM actor_attempts WHERE application_id = $app AND invocation_id = $id";
            count.Parameters.AddWithValue("$app", App);
            count.Parameters.AddWithValue("$id", id);
            Assert.Equal(1L, Assert.IsType<long>(count.ExecuteScalar()));
        }
        finally { directory.Delete(recursive: true); }
    }

    // Reuse the checked program and preserve SQLite's existing core access boundary.
    private static async Task<IAsyncDisposable> StartHost(ActorSqliteTargetedIntake intake)
    {
        var providerType = typeof(ActorSqliteTargetedExecutionTests).GetNestedType("Provider", BindingFlags.NonPublic)!;
        var provider = Activator.CreateInstance(providerType, nonPublic: true)!;
        Func<int, Task<int>> read = _ => throw new InvalidOperationException("The expired invocation must never run.");
        providerType.GetProperty("Read", Instance)!.SetValue(provider, read);
        var start = (Task)InvokeFixture("Ready", intake, provider, Selected, "number");
        await start;
        return Assert.IsAssignableFrom<IAsyncDisposable>(Property(start, "Result"));
    }

    private static object InvokeFixture(string name, params object[] arguments) => typeof(ActorSqliteTargetedExecutionTests)
        .GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, arguments)!;

    private static object? Property(object instance, string property) => instance.GetType().GetProperty(property, Instance)!.GetValue(instance);

    private sealed class Clock : TimeProvider
    {
        internal long Ticks { get; set; } = new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero).UtcTicks;
        public override DateTimeOffset GetUtcNow() => new(Ticks, TimeSpan.Zero);
    }
}
