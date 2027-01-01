using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteScheduleStateTests
{
    private const string App = "schedule-app";
    private const string Cron = "30 2 * * *";
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly DateTimeOffset Activation = new DateTimeOffset(2026, 5, 3, 10, 1, 2, TimeSpan.Zero).AddTicks(7);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(15);

    [Fact]
    public void ReopensExactCalendarAndInitialBoundaryWithoutImplicitWork()
    {
        using var file = new StoreFile();
        Assert.Null(file.Store.Read("nightly"));
        Assert.Equal(4L, file.Version);
        var snapshot = Rules("2026c", 3600);
        var first = Initialize(file.Store, zone: "Example/Alias", snapshot: snapshot,
            policy: Policy("CatchUp", 2, TimeSpan.FromMinutes(13)));
        var reopened = Assert.IsType<ActorSqliteScheduleState>(file.Store.Read("nightly"));
        Assert.Equal(Activation, first.Progress);
        Assert.Equal(Activation, reopened.Definition.ActivatedAt);
        Assert.Equal(Activation, reopened.Progress);
        Assert.Equal(0, reopened.DiscardedCount);
        Assert.Equal("r1", reopened.Definition.Revision);
        Assert.Equal(Cron, reopened.Definition.Expression);
        Assert.Equal("Example/Zone", file.Scalar("SELECT canonical_zone FROM actor_schedule_state"));
        Assert.Equal("2026c", file.Scalar("SELECT rule_release FROM actor_schedule_state"));
        Assert.Equal(Property(Property(snapshot, "Artifact"), "Fingerprint"),
            file.Scalar("SELECT rule_fingerprint FROM actor_schedule_state"));
        Assert.Equal("catch-up", file.Scalar("SELECT missed_policy FROM actor_schedule_state"));
        Assert.Equal(2L, file.Scalar("SELECT maximum_count FROM actor_schedule_state"));
        Assert.Equal(TimeSpan.FromMinutes(13).Ticks, file.Scalar("SELECT maximum_age_ticks FROM actor_schedule_state"));

        var replay = Initialize(file.Store, zone: "Example/Zone", snapshot: snapshot,
            policy: Policy("CatchUp", 2, TimeSpan.FromMinutes(13)));
        Assert.Equal(reopened.Progress, replay.Progress);
        Assert.Equal(1L, file.Scalar("SELECT count(*) FROM actor_schedule_state"));
        Assert.Equal(0L, file.Scalar("SELECT count(*) FROM actor_invocations"));
        Assert.Throws<SqliteException>(() =>
            file.Scalar("UPDATE actor_schedule_state SET application_id = 'other'"));
    }

    [Fact]
    public void RefusesConflictingInitializationsAndInvalidInputsWithoutWriting()
    {
        using var file = new StoreFile();
        Assert.Throws<ArgumentException>(() => Initialize(file.Store, zone: ""));
        Assert.Throws<ArgumentException>(() => Initialize(file.Store, expression: "wrong"));
        Assert.Throws<ArgumentException>(() => Initialize(file.Store, activation: Activation.ToOffset(TimeSpan.FromHours(2))));
        var wrongApp = new ActorSqliteScheduleStore(file.Path, "wrong");
        Assert.Throws<InvalidOperationException>(() => Initialize(wrongApp));
        Assert.Throws<InvalidOperationException>(() => wrongApp.Read("nightly"));
        Assert.Equal(4L, file.Version);

        var snapshot = Rules("2026c", 3600);
        Initialize(file.Store, zone: "Example/Zone", snapshot: snapshot);
        Assert.Throws<InvalidOperationException>(() => Initialize(file.Store, revision: "r2",
            zone: "Example/Zone", snapshot: snapshot));
        Assert.Throws<InvalidOperationException>(() => Initialize(file.Store,
            zone: "Example/Zone", snapshot: Rules("2026c", 7200)));
        Assert.Throws<InvalidOperationException>(() => Initialize(file.Store,
            zone: "Example/Zone", snapshot: snapshot, policy: Policy("CatchUp", 1, TimeSpan.MaxValue)));
        Assert.Throws<InvalidOperationException>(() => Initialize(file.Store, expression: "* * * * *",
            zone: "Example/Zone", snapshot: snapshot));
        Assert.Equal("r1", file.Store.Read("nightly")!.Definition.Revision);
        Assert.Equal(Cron, file.Store.Read("nightly")!.Definition.Expression);
        Assert.Equal("run-once", file.Scalar("SELECT missed_policy FROM actor_schedule_state"));
    }

    [Fact]
    public void FailedFirstWriteRollsBackScheduleAndVersion()
    {
        using var file = new StoreFile();
        var failing = new ActorSqliteScheduleStore(file.Path, App, beforeCommit: () => throw new IOException("stop"));
        Assert.Throws<IOException>(() => Initialize(failing));
        Assert.Equal(4L, file.Version);
        Assert.Null(file.Store.Read("nightly"));
        Assert.Equal(0L, file.Scalar("""
            SELECT count(*) FROM sqlite_master
            WHERE name IN ('actor_schedule_state', 'actor_delivery_retry_policies', 'actor_invocation_retry_policies', 'actor_ownership_clock')
            """));

        Initialize(file.Store, policy: Policy("Skip"));
        Assert.Equal((long)ActorSqliteScheduleStore.SchemaVersion, file.Version);
        Assert.Equal("UTC", file.Scalar("SELECT canonical_zone FROM actor_schedule_state"));
        Assert.Equal(DBNull.Value, file.Scalar("SELECT rule_fingerprint FROM actor_schedule_state"));
        Assert.Equal("skip", file.Scalar("SELECT missed_policy FROM actor_schedule_state"));
        Assert.Equal(Activation, file.Store.Read("nightly")!.Progress);
    }

    [Fact]
    public async Task CompetingDefinitionsCanOnlyCommitOneRevision()
    {
        using var file = new StoreFile();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<string?> InitializeAfterStart(string revision)
        {
            await start.Task;
            try
            {
                return (await Task.Run(() => Initialize(file.Store, revision: revision))).Definition.Revision;
            }
            catch (InvalidOperationException error) when (error.Message == "An initial schedule cannot replace a stored definition.")
            {
                return null;
            }
        }

        var contenders = new[] { InitializeAfterStart("a"), InitializeAfterStart("b") };
        start.SetResult();
        var winner = Assert.Single((await Task.WhenAll(contenders).WaitAsync(Deadline)).OfType<string>());
        Assert.Equal(winner, file.Store.Read("nightly")!.Definition.Revision);
        Assert.Equal(1L, file.Scalar("SELECT count(*) FROM actor_schedule_state"));
    }

    [Fact]
    public void PreservesAcceptedPublicationRetriesAndAcceptsNewOnesAfterUpgrade()
    {
        using var file = new StoreFile();
        var oldPublication = AcceptPublication(file, "before", TimeSpan.FromMinutes(1));
        Assert.Equal(7L, file.Version);
        Initialize(file.Store);
        var newPublication = AcceptPublication(file, "after", TimeSpan.FromMinutes(2));
        Assert.Equal((long)ActorSqliteScheduleStore.SchemaVersion, file.Version);

        var expansion = new ActorSqlitePublicationExpansion(file.Path, App);
        Assert.NotNull(expansion.Expand(oldPublication, "subscription"));
        Assert.NotNull(expansion.Expand(newPublication, "subscription"));
        Assert.Equal(2L, file.Scalar("SELECT count(*) FROM actor_invocation_retry_policies"));
        Assert.Equal(TimeSpan.FromMinutes(3).Ticks, file.Scalar("SELECT sum(delay_ticks) FROM actor_invocation_retry_policies"));
        Assert.Equal(Activation, file.Store.Read("nightly")!.Progress);
    }

    private static Guid AcceptPublication(StoreFile file, string submissionId, TimeSpan delay)
    {
        var publication = Guid.NewGuid();
        var policies = new Dictionary<string, ActorSqliteRetryPolicy> { ["target"] = new(2, delay, true) };
        var intake = new ActorSqlitePublicationIntake(file.Path, App, retryPolicies: policies);
        var request = New(Core("PublicationRequest"), App, submissionId, new byte[] { 42 }, new byte[] { 1 }, Array.Empty<byte>());
        var selector = typeof(ActorSqliteScheduleStateTests).GetMethod(nameof(Select), Static)!
            .MakeGenericMethod(Core("PublicationIntent")).Invoke(null, null);
        var accepted = Call(intake, "Accept", request, publication, selector);
        Assert.Equal(publication, Property(Property(accepted, "Record"), "PublicationId"));
        return publication;
    }

    private static Func<T[]> Select<T>() => () => [(T)New(typeof(T), "subscription", "target", "selected")];

    // The provider can use the core's internal calendar types. The established
    // SQLite test assembly seam is the provider, so construct those inputs via reflection.
    private static ActorSqliteScheduleState Initialize(ActorSqliteScheduleStore store,
        string revision = "r1", string expression = Cron, string? zone = null,
        object? snapshot = null, object? policy = null, DateTimeOffset? activation = null) =>
        Assert.IsType<ActorSqliteScheduleState>(Call(store, "Initialize", "nightly", revision,
            expression, zone, snapshot, policy ?? Policy("RunOnce"), activation ?? Activation));

    private static object Rules(string release, int offset)
    {
        var transitionType = Core("ScheduleOffsetTransition");
        var transitions = Array.CreateInstance(transitionType, 1);
        var zoneType = Core("ScheduleZoneData");
        var zones = Array.CreateInstance(zoneType, 1);
        // The inputs exercise stable artifact identity, with exact UTC-second transitions.
        transitions.SetValue(New(transitionType, Activation.AddTicks(-7).AddDays(-10), offset), 0);
        zones.SetValue(New(zoneType, "Example/Zone", Activation.AddTicks(-7).AddDays(10), transitions), 0);
        return New(Core("ScheduleRuleSnapshot"), release, zones,
            new KeyValuePair<string, string>[] { new("Example/Alias", "Example/Zone") });
    }

    private static object Policy(string name, params object?[] args)
    {
        var type = Core("ScheduleRecoveryPolicy");
        return args.Length == 0 ? type.GetProperty(name, Static)!.GetValue(null)! : type.GetMethod(name, Static)!.Invoke(null, args)!;
    }

    private static Type Core(string name) => typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;

    private static object New(Type type, params object?[] args) =>
        Activator.CreateInstance(type, Instance, null, args, null)!;

    private static object Property(object owner, string name) => owner.GetType().GetProperty(name, Instance)!.GetValue(owner)!;

    private static object Call(object owner, string method, params object?[] args)
    {
        try { return owner.GetType().GetMethod(method, Instance)!.Invoke(owner, args)!; }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-schedule-state-");

        internal StoreFile()
        {
            Path = System.IO.Path.Combine(directory.FullName, "runtime.db");
            using var connection = ActorSqliteDatabase.OpenAndBind(Path, App);
        }

        internal string Path { get; }
        internal ActorSqliteScheduleStore Store => new(Path, App);
        internal long Version => Assert.IsType<long>(Scalar("PRAGMA user_version"));

        internal object? Scalar(string sql)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar();
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
