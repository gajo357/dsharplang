using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteScheduleRevisionTests
{
    private const string App = "schedule-revision-app";
    private const string Name = "nightly";
    private const string Zone = "Example/Zone";
    private const string ChildDirectory = "DSHARP_SQLITE_SCHEDULE_REVISION_CHILD_DIRECTORY";
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly DateTimeOffset Start = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Boundary = Start.AddMinutes(4);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(45);

    [Fact]
    public void RetainsOldWorkAndAssignsTheBoundaryOnlyToTheRetiringRevision()
    {
        using var file = new StoreFile();
        Initialize(file.Store, "RunOnce");
        Assert.True(Commit(file.Store, Complete(file.Store, Start.AddMinutes(2)), 10));
        var queuedBeforeHandoff = Assert.Single(file.Occurrences());
        var scan = Complete(file.Store, Boundary);
        var stale = Complete(file.Store, Boundary.AddMinutes(1));
        var retry = new ActorSqliteRetryPolicy(2, TimeSpan.FromSeconds(7), true);
        Assert.True(Activate(file.Store, scan, retry: retry));

        var reopened = file.Store;
        AssertReplacement(reopened);
        Assert.Equal(new Retirement("r1", Boundary.UtcTicks, 2), Assert.Single(file.Retirements()));
        var previous = file.Occurrences();
        Assert.Collection(previous,
            row => Assert.Equal(queuedBeforeHandoff, row),
            row => Assert.Equal(("r1", Boundary.UtcTicks), (row.Revision, row.Ticks)));
        Assert.False(Commit(reopened, stale, 10));
        Assert.False(Activate(reopened, scan));

        var next = Boundary.AddMinutes(1);
        Assert.True(Commit(reopened, Complete(reopened, next), 20));
        var current = file.Occurrences();
        Assert.Equal(previous, current[..2]);
        Assert.Equal(("r2", next.UtcTicks), (current[2].Revision, current[2].Ticks));
        Assert.Equal("{\"amount\":10}"u8.ToArray(), file.Work(current[1]).Payload);
        Assert.Equal("{\"amount\":20}"u8.ToArray(), file.Work(current[2]).Payload);
        Assert.Null(file.Work(current[1]).ParentInvocationId);
        Assert.Equal(3, file.Count("actor_invocations"));

        var clock = new Clock(Boundary);
        var ownership = new ActorSqliteTargetedOwnership(file.Path, App, TimeSpan.FromSeconds(10), clock);
        var lease = Assert.IsType<ActorSqliteClaim>(ownership.Claim(current[1].Invocation)).Lease;
        clock.Now = new(lease.UntilUtcTicks, TimeSpan.Zero);
        Assert.True(ownership.RecoverExpired(lease));
        Assert.Null(ownership.Claim(lease.InvocationId));
        clock.Now += retry.Delay;
        var nextLease = Assert.IsType<ActorSqliteClaim>(ownership.Claim(lease.InvocationId)).Lease;
        Assert.NotEqual(lease.AttemptId, nextLease.AttemptId);
        Assert.Equal(lease.InvocationId, nextLease.InvocationId);
        Assert.Equal(current, file.Occurrences());
    }

    [Fact]
    public void PinsBothRuleArtifactsAndRefusesUnavailableReplacementCoverage()
    {
        using var file = new StoreFile();
        var oldRules = Rules(45);
        var newRules = Rules(30);
        Initialize(file.Store, "RunOnce", oldRules);
        var scan = Complete(file.Store, Boundary, oldRules);
        Assert.Throws<InvalidOperationException>(() => Begin(file.Store, Boundary, newRules));
        Assert.Throws<ArgumentException>(() => Activate(file.Store, scan, zone: Zone));
        Assert.Throws<ArgumentOutOfRangeException>(() => Activate(file.Store, scan, zone: Zone,
            rules: Rules(30, Boundary.AddSeconds(-1))));
        Assert.Equal(8, file.Version);
        Assert.Equal(Start, file.Store.Read(Name)!.Progress);
        Assert.Equal(0, file.ScheduleExtensionCount);

        Assert.True(Activate(file.Store, scan, zone: Zone, rules: newRules));
        var old = Assert.Single(file.Occurrences());
        Assert.Equal(("r1", Boundary.AddSeconds(-45).UtcTicks), (old.Revision, old.Ticks));
        Assert.Throws<InvalidOperationException>(() => Begin(file.Store, Boundary.AddMinutes(1), oldRules));
        Assert.True(Commit(file.Store, Complete(file.Store, Boundary.AddMinutes(1), newRules), 20));
        var replacement = file.Occurrences()[1];
        Assert.Equal(("r2", Boundary.AddSeconds(30).UtcTicks), (replacement.Revision, replacement.Ticks));
    }

    [Fact]
    public void RejectsIncompleteAndStaleScansAndNeverReusesAnEmptyRevision()
    {
        using var file = new StoreFile();
        Initialize(file.Store, "Skip");
        var incomplete = Begin(file.Store, Boundary);
        Assert.False(incomplete.Advance(1));
        Assert.Throws<InvalidOperationException>(() => Activate(file.Store, incomplete));
        var stale = Complete(file.Store, Boundary);
        Assert.True(Commit(file.Store, Complete(file.Store, Start.AddMinutes(2)), 10));
        Assert.False(Activate(file.Store, stale));
        Assert.False(Activate(file.Store, Complete(file.Store, Start.AddMinutes(1))));
        Assert.Equal(Start.AddMinutes(2), file.Store.Read(Name)!.Progress);
        Assert.Equal(9, file.Version);

        Assert.True(Activate(file.Store, Complete(file.Store, Boundary)));
        Assert.Empty(file.Occurrences());
        Assert.Equal(new Retirement("r1", Boundary.UtcTicks, 4), Assert.Single(file.Retirements()));
        var next = Complete(file.Store, Boundary.AddMinutes(1));
        Assert.False(Activate(file.Store, next, revision: "r1"));
        Assert.False(Activate(file.Store, next, revision: "r2"));
        AssertReplacement(file.Store);
        Assert.Empty(file.Occurrences());
    }

    [Fact]
    public async Task CompetingReplacementsFinalizeTheOldRevisionOnce()
    {
        using var file = new StoreFile();
        Initialize(file.Store, "CatchUp");
        var first = Complete(file.Store, Boundary);
        var second = Complete(file.Store, Boundary);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Replace(ActorSqliteScheduleRecovery scan, string revision)
        {
            await start.Task;
            return await Task.Run(() => Activate(file.Store, scan, revision: revision));
        }
        var contenders = new[] { Replace(first, "r2"), Replace(second, "r3") };
        start.SetResult();
        var results = await Task.WhenAll(contenders).WaitAsync(Deadline);
        Assert.Single(results, committed => committed);
        AssertReplacement(file.Store, results[0] ? "r2" : "r3");
        AssertCommittedRetirement(file);
    }

    [Fact]
    public void FailedReplacementAndCancellationRollBackEvenAlreadyStagedWork()
    {
        using var file = new StoreFile();
        Initialize(file.Store, "CatchUp");
        file.Execute("""
            CREATE TRIGGER reject_schedule_replacement BEFORE UPDATE OF revision ON actor_schedule_state
            BEGIN SELECT RAISE(ABORT, 'replacement refused'); END
            """);
        Assert.Contains("replacement refused", Assert.Throws<SqliteException>(
            () => Activate(file.Store, Complete(file.Store, Boundary))).Message);
        AssertOriginal(file);
        file.Execute("DROP TRIGGER reject_schedule_replacement");

        using var cancellation = new CancellationTokenSource();
        var cancelling = new ActorSqliteScheduleStore(file.Path, App, beforeCommit: cancellation.Cancel);
        Assert.Throws<OperationCanceledException>(() =>
            Activate(cancelling, Complete(cancelling, Boundary), cancellationToken: cancellation.Token));
        AssertOriginal(file);
        Assert.True(Activate(file.Store, Complete(file.Store, Boundary)));
        AssertReplacement(file.Store);
        AssertCommittedRetirement(file);
    }

    [Fact]
    public Task ProcessDeathBeforeCommitLeavesTheOldRevisionActive() => CrashAtCommit(after: false);

    [Fact]
    public Task ProcessDeathAfterCommitKeepsTheNewRevisionAndOldWork() => CrashAtCommit(after: true);

    private static async Task CrashAtCommit(bool after)
    {
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } directory)
        {
            void Pause()
            {
                File.WriteAllText(Path.Combine(directory, "paused"), "ready");
                using var never = new ManualResetEventSlim();
                Assert.True(never.Wait(TimeSpan.FromMinutes(1)), "Parent did not stop the writer.");
            }

            var store = new ActorSqliteScheduleStore(Path.Combine(directory, "actors.db"), App,
                beforeCommit: after ? null : Pause, afterCommit: after ? Pause : null);
            Activate(store, Complete(store, Boundary));
            throw new InvalidOperationException("The writer returned an acknowledgement.");
        }

        using var file = new StoreFile();
        Initialize(file.Store, "CatchUp");
        var originalScan = Complete(file.Store, Boundary);
        var testName = after ? nameof(ProcessDeathAfterCommitKeepsTheNewRevisionAndOldWork)
            : nameof(ProcessDeathBeforeCommitLeavesTheOldRevisionActive);
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "vstest", typeof(ActorSqliteScheduleRevisionTests).Assembly.Location,
                $"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteScheduleRevisionTests).FullName}.{testName}" }
        };
        start.Environment[ChildDirectory] = file.DirectoryPath;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        var marker = Path.Combine(file.DirectoryPath, "paused");
        try
        {
            var elapsed = Stopwatch.StartNew();
            while (!File.Exists(marker) && !process.HasExited && elapsed.Elapsed < Deadline)
                await Task.Delay(20);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync().WaitAsync(Deadline);
        }
        Assert.True(File.Exists(marker), await stdout + await stderr);

        if (after)
        {
            AssertReplacement(file.Store);
            AssertCommittedRetirement(file);
            var committed = file.Occurrences();
            Assert.False(Activate(file.Store, originalScan));
            Assert.Equal(committed, file.Occurrences());
        }
        else
        {
            AssertOriginal(file);
            Assert.True(Activate(file.Store, originalScan));
            AssertReplacement(file.Store);
            AssertCommittedRetirement(file);
        }
    }

    private static void AssertReplacement(ActorSqliteScheduleStore store, string revision = "r2")
    {
        var active = store.Read(Name)!;
        Assert.Equal(revision, active.Definition.Revision);
        Assert.Equal(Boundary, active.Definition.ActivatedAt);
        Assert.Equal(Boundary, active.Progress);
        Assert.Equal(0, active.DiscardedCount);
    }

    private static void AssertOriginal(StoreFile file)
    {
        var active = file.Store.Read(Name)!;
        Assert.Equal(("r1", Start, 0L), (active.Definition.Revision, active.Progress, active.DiscardedCount));
        Assert.Equal(8, file.Version);
        Assert.Equal(0, file.ScheduleExtensionCount);
        Assert.Equal(0, file.Count("actor_submissions"));
        Assert.Equal(0, file.Count("actor_invocations"));
    }

    private static void AssertCommittedRetirement(StoreFile file)
    {
        Assert.Equal(10, file.Version);
        Assert.Equal(new Retirement("r1", Boundary.UtcTicks, 2), Assert.Single(file.Retirements()));
        Assert.Equal(2, file.Count("actor_invocations"));
        Assert.Equal(new[] { Boundary.AddMinutes(-1).UtcTicks, Boundary.UtcTicks }, file.Occurrences().Select(row => row.Ticks));
        Assert.All(file.Occurrences(), row => Assert.Equal("r1", row.Revision));
    }

    private static void Initialize(ActorSqliteScheduleStore store, string policy, object? rules = null) =>
        Call(typeof(ActorSqliteScheduleStore).GetMethod("Initialize", Members)!, store,
            Name, "r1", "* * * * *", rules is null ? null : Zone, rules, Policy(policy), Start);

    private static ActorSqliteScheduleRecovery Begin(ActorSqliteScheduleStore store, DateTimeOffset cutoff, object? rules = null) =>
        Assert.IsType<ActorSqliteScheduleRecovery>(Call(typeof(ActorSqliteScheduleStore).GetMethod("BeginRecovery", Members)!,
            store, Name, rules, cutoff));

    private static ActorSqliteScheduleRecovery Complete(ActorSqliteScheduleStore store, DateTimeOffset cutoff, object? rules = null)
    {
        var scan = Begin(store, cutoff, rules);
        while (!scan.Advance(3)) { }
        return scan;
    }

    private static bool Activate(ActorSqliteScheduleStore store, ActorSqliteScheduleRecovery scan, string revision = "r2",
        string? zone = null, object? rules = null, ActorSqliteRetryPolicy? retry = null,
        CancellationToken cancellationToken = default) =>
        Assert.IsType<bool>(Call(typeof(ActorSqliteScheduleStore).GetMethod("ActivateRevision", Members)!
            .MakeGenericMethod(typeof(long), typeof(Unit)), store,
            scan, revision, "* * * * *", zone, rules, Policy("RunOnce"), Route(), 10L, retry, cancellationToken));

    private static bool Commit(ActorSqliteScheduleStore store, ActorSqliteScheduleRecovery scan, long amount) =>
        Assert.IsType<bool>(Call(typeof(ActorSqliteScheduleStore).GetMethod("CommitRecovery", Members)!
            .MakeGenericMethod(typeof(long), typeof(Unit)), store, scan, Route(), amount, null, CancellationToken.None));

    private static object Policy(string name)
    {
        var type = Core("ScheduleRecoveryPolicy");
        return name == "CatchUp"
            ? Call(type.GetMethod(name, Members)!, null, 2, TimeSpan.FromMinutes(3))!
            : type.GetProperty(name, Members)!.GetValue(null)!;
    }

    private static object Rules(int offset, DateTimeOffset? coveredUntil = null)
    {
        var transitionType = Core("ScheduleOffsetTransition");
        var transitions = Array.CreateInstance(transitionType, 1);
        transitions.SetValue(New(transitionType, Start.AddDays(-10), offset), 0);
        var zoneType = Core("ScheduleZoneData");
        var zones = Array.CreateInstance(zoneType, 1);
        zones.SetValue(New(zoneType, Zone, coveredUntil ?? Start.AddDays(10), transitions), 0);
        return New(Core("ScheduleRuleSnapshot"), "2026c", zones, Array.Empty<KeyValuePair<string, string>>());
    }

    private static object Route()
    {
        var fieldType = Core("JsonRecordField");
        var fields = Array.CreateInstance(fieldType, 1);
        fields.SetValue(New(fieldType, "amount", Enum.Parse(Core("JsonRecordFieldKind"), "Int64"), false, null, null), 0);
        var schema = New(Core("JsonScalarRecordSchema"), fields);
        var codec = Core("TargetedJsonContract`1");
        var input = Call(codec.MakeGenericType(typeof(long)).GetMethod("Record", Members)!, null,
            "input", schema, (Func<long, object?[]>)(value => [value]));
        var result = Call(codec.MakeGenericType(typeof(Unit)).GetMethod("Unit", Members)!, null, "result");
        return New(Core("TargetedIntakeRoute`2").MakeGenericType(typeof(long), typeof(Unit)),
            "Demo.Orders", "orders", "orders.default", input, result);
    }

    private static Type Core(string name) => typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;
    private static object New(Type type, params object?[] arguments) =>
        Activator.CreateInstance(type, Members, null, arguments, null)!;

    private static object? Call(MethodInfo method, object? instance, params object?[] arguments)
    {
        try { return method.Invoke(instance, arguments); }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private readonly record struct Unit;
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record Occurrence(string Revision, long Ticks, string Invocation);
    private sealed record Retirement(string Revision, long Ticks, long Discards);

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-schedule-revision-");

        internal StoreFile()
        {
            using var connection = ActorSqliteDatabase.OpenAndBind(Path, App);
        }

        internal string DirectoryPath => directory.FullName;
        internal string Path => System.IO.Path.Combine(DirectoryPath, "actors.db");
        internal ActorSqliteScheduleStore Store => new(Path, App);
        internal long Version => Scalar("PRAGMA user_version");
        internal long ScheduleExtensionCount => Scalar("""
            SELECT count(*) FROM sqlite_master WHERE type = 'table'
            AND name IN ('actor_schedule_occurrences', 'actor_schedule_retired_revisions')
            """);
        internal long Count(string table) => Scalar($"SELECT count(*) FROM {table}");
        internal ActorSqlitePinnedWork Work(Occurrence occurrence) =>
            Assert.IsType<ActorSqlitePinnedWork>(ActorSqlitePinnedWorkReader.Read(Path, App, occurrence.Invocation));

        internal Occurrence[] Occurrences() => ReadRows("""
            SELECT revision, scheduled_utc_ticks, invocation_id
            FROM actor_schedule_occurrences ORDER BY scheduled_utc_ticks
            """, row => new Occurrence(row.GetString(0), row.GetInt64(1), row.GetString(2)));

        internal Retirement[] Retirements() => ReadRows("""
            SELECT revision, finalized_utc_ticks, discarded_count
            FROM actor_schedule_retired_revisions WHERE application_id = 'schedule-revision-app' AND name = 'nightly'
            """, row => new Retirement(row.GetString(0), row.GetInt64(1), row.GetInt64(2)));

        private T[] ReadRows<T>(string sql, Func<SqliteDataReader, T> map)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            using var reader = command.ExecuteReader();
            var rows = new List<T>();
            while (reader.Read()) rows.Add(map(reader));
            return rows.ToArray();
        }

        internal void Execute(string sql)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        private long Scalar(string sql)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return Assert.IsType<long>(command.ExecuteScalar());
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
