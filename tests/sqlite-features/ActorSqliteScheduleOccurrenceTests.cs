using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteScheduleOccurrenceTests
{
    private const string App = "schedule-occurrence-app";
    private const string Name = "nightly";
    private const string Target = "orders";
    private const string Implementation = "orders.default";
    private const string ChildDirectory = "DSHARP_SQLITE_SCHEDULE_OCCURRENCE_CHILD_DIRECTORY";
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly DateTimeOffset Activation = new(2027, 1, 1, 10, 0, 30, TimeSpan.Zero);
    private static readonly DateTimeOffset Cutoff = Activation.AddSeconds(270);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(45);

    [Theory]
    [InlineData("Skip", 0, 5)]
    [InlineData("RunOnce", 1, 4)]
    [InlineData("CatchUp", 2, 3)]
    public void CommitsRecoveryPolicyAndStableQueueKeysThroughReopen(string policy, int retained, long discarded)
    {
        using var file = new StoreFile();
        Initialize(file.Store, policy);
        var recovery = Scan(file.Store);
        Assert.True(Commit(file.Store, recovery));
        Assert.Equal(Cutoff, file.Store.Read(Name)!.Progress);
        Assert.Equal(discarded, file.Store.Read(Name)!.DiscardedCount);
        Assert.Equal(retained, file.Count("actor_invocations"));
        var occurrences = file.Occurrences();
        var expected = Enumerable.Range(1, retained)
            .Select(index => Cutoff.AddMinutes(index - retained).UtcTicks).ToArray();
        Assert.Equal(expected, occurrences.Select(row => row.Ticks));
        foreach (var occurrence in occurrences)
        {
            Assert.Equal((App, Name, "r1"), (occurrence.App, occurrence.Name, occurrence.Revision));
            var work = Assert.IsType<ActorSqlitePinnedWork>(ActorSqlitePinnedWorkReader.Read(file.Path, App, occurrence.Invocation));
            Assert.Equal(Target, work.RequestedActorId);
            Assert.Equal(Implementation, work.SelectedActorId);
            Assert.Equal("dispatch", work.Operation);
            Assert.Null(work.ParentInvocationId);
            Assert.Null(work.PublicationId);
            Assert.Equal(Metadata(), work.Contract);
            Assert.Equal("{\"amount\":17}"u8.ToArray(), work.Payload);
        }

        Assert.False(Commit(file.Store, recovery));
        Assert.True(Commit(file.Store, Scan(file.Store, cutoff: Activation)));
        Assert.Equal(retained, file.Count("actor_invocations"));
        Assert.Equal(occurrences, file.Occurrences());
        Assert.Equal(discarded, file.Store.Read(Name)!.DiscardedCount);
    }

    [Fact]
    public void PinsRulesAndPreservesAnOccurrenceWithSecondPrecision()
    {
        using var file = new StoreFile();
        var snapshot = Rules(45);
        Initialize(file.Store, "RunOnce", "Example/Zone", snapshot);
        var due = Activation.AddSeconds(45);
        Assert.Throws<InvalidOperationException>(() => Begin(file.Store, due, null));
        Assert.Throws<InvalidOperationException>(() => Begin(file.Store, due, Rules(30)));
        Assert.Equal(8, file.Version);
        var scan = Begin(file.Store, due, snapshot);
        Assert.True(scan.Advance(10));
        Assert.True(Commit(file.Store, scan));
        Assert.Equal(due.UtcTicks, Assert.Single(file.Occurrences()).Ticks);
        Assert.Equal(due, file.Store.Read(Name)!.Progress);
    }

    [Fact]
    public async Task CompetingScansShareOneProgressCommitAndUseExistingAttemptRetry()
    {
        using var file = new StoreFile();
        Initialize(file.Store, "RunOnce");
        var first = Scan(file.Store);
        var second = Scan(file.Store);
        var retry = new ActorSqliteRetryPolicy(2, TimeSpan.FromSeconds(7), true);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Compete(ActorSqliteScheduleRecovery scan)
        {
            await start.Task;
            return await Task.Run(() => Commit(file.Store, scan, retry));
        }
        var contenders = new[] { Compete(first), Compete(second) };
        start.SetResult();
        Assert.Single(await Task.WhenAll(contenders).WaitAsync(Deadline), committed => committed);
        Assert.Equal(4, file.Store.Read(Name)!.DiscardedCount);

        var occurrence = Assert.Single(file.Occurrences());
        var clock = new Clock(Cutoff);
        var owner = new ActorSqliteTargetedOwnership(file.Path, App, TimeSpan.FromSeconds(10), clock);
        var lease = Assert.IsType<ActorSqliteClaim>(owner.Claim(occurrence.Invocation)).Lease;
        clock.Now = new(lease.UntilUtcTicks, TimeSpan.Zero);
        Assert.True(owner.RecoverExpired(lease));
        Assert.Null(owner.Claim(occurrence.Invocation));
        clock.Now += retry.Delay;
        var next = Assert.IsType<ActorSqliteClaim>(owner.Claim(occurrence.Invocation)).Lease;
        Assert.NotEqual(lease.AttemptId, next.AttemptId);
        Assert.Equal(occurrence.Invocation, next.InvocationId);
        Assert.Equal(occurrence, Assert.Single(file.Occurrences()));
        Assert.Equal(1, file.Count("actor_invocations"));
    }

    [Fact]
    public void RefusesStaleRevisionIncompleteOrCancelledRecovery()
    {
        using var file = new StoreFile();
        Initialize(file.Store, "RunOnce");
        var scan = file.Store.BeginRecovery(Name, null, Cutoff);
        Assert.False(scan.Advance(1));
        Assert.Throws<InvalidOperationException>(() => Commit(file.Store, scan));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => scan.Advance(1, cancellation.Token));
        Assert.Throws<InvalidOperationException>(() => Commit(file.Store, scan));

        var stale = Scan(file.Store);
        // A trusted test fixture changes only the revision to isolate that fence.
        file.Execute("UPDATE actor_schedule_state SET revision = 'r2'");
        Assert.False(Commit(file.Store, stale));
        var fresh = Scan(file.Store);
        using var duringCommit = new CancellationTokenSource();
        var cancelCommit = new ActorSqliteScheduleStore(file.Path, App, beforeCommit: duringCommit.Cancel);
        Assert.Throws<OperationCanceledException>(() => Commit(cancelCommit, fresh, cancellationToken: duringCommit.Token));
        Assert.Equal(Activation, file.Store.Read(Name)!.Progress);
        Assert.Equal("r2", file.Store.Read(Name)!.Definition.Revision);
        Assert.Equal(8, file.Version);
        Assert.Equal(0, file.Count("actor_invocations"));
    }

    [Fact]
    public void FailedSecondOccurrenceRollsBackWorkAndCounters()
    {
        using var file = new StoreFile();
        Initialize(file.Store, "CatchUp");
        file.Execute("""
            CREATE TRIGGER fail_second_schedule_invocation BEFORE INSERT ON actor_invocations
              WHEN (SELECT COUNT(*) FROM actor_invocations) = 1
            BEGIN SELECT RAISE(ABORT, 'second write failed'); END
            """);
        Assert.Contains("second write failed", Assert.Throws<SqliteException>(() => Commit(file.Store, Scan(file.Store))).Message);
        Assert.Equal(8, file.Version);
        Assert.Equal(0, file.Count("actor_submissions"));
        Assert.Equal(0, file.Count("actor_invocations"));
        Assert.Equal(Activation, file.Store.Read(Name)!.Progress);
        Assert.Equal(0, file.Store.Read(Name)!.DiscardedCount);
        file.Execute("DROP TRIGGER fail_second_schedule_invocation");
        Assert.True(Commit(file.Store, Scan(file.Store)));
        Assert.Equal(2, file.Occurrences().Length);
    }

    [Fact]
    public Task ProcessDeathBeforeCommitLeavesOriginalProgress() => CrashAtCommit(after: false);

    [Fact]
    public Task ProcessDeathAfterCommitRetainsEveryEffect() => CrashAtCommit(after: true);

    private static async Task CrashAtCommit(bool after)
    {
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } directory)
        {
            void Pause()
            {
                File.WriteAllText(Path.Combine(directory, "paused"), "ready");
                using var never = new ManualResetEventSlim();
                Assert.True(never.Wait(TimeSpan.FromMinutes(1)), "Parent did not stop the child.");
            }
            var store = new ActorSqliteScheduleStore(Path.Combine(directory, "actors.db"), App,
                beforeCommit: after ? null : Pause, afterCommit: after ? Pause : null);
            Commit(store, Scan(store));
            throw new InvalidOperationException("The child returned an acknowledgement.");
        }

        using var file = new StoreFile();
        Initialize(file.Store, "CatchUp");
        var name = after ? nameof(ProcessDeathAfterCommitRetainsEveryEffect) : nameof(ProcessDeathBeforeCommitLeavesOriginalProgress);
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "vstest", typeof(ActorSqliteScheduleOccurrenceTests).Assembly.Location,
                $"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteScheduleOccurrenceTests).FullName}.{name}" }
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

        Assert.Equal(after ? Cutoff : Activation, file.Store.Read(Name)!.Progress);
        Assert.Equal(after ? 3 : 0, file.Store.Read(Name)!.DiscardedCount);
        Assert.Equal(after ? 2 : 0, file.Count("actor_submissions"));
        Assert.Equal(after ? 2 : 0, file.Count("actor_invocations"));
        var retained = after ? file.Occurrences() : [];
        Assert.Equal(after ? 2 : 0, retained.Length);
        Assert.True(Commit(file.Store, Scan(file.Store)));
        var committed = file.Occurrences();
        Assert.Equal(2, committed.Length);
        if (after) Assert.Equal(retained, committed);
        Assert.Equal(3, file.Store.Read(Name)!.DiscardedCount);
    }

    private static void Initialize(ActorSqliteScheduleStore store, string policy,
        string? zone = null, object? snapshot = null)
    {
        var type = Core("ScheduleRecoveryPolicy");
        var value = policy == "CatchUp"
            ? Call(type.GetMethod(policy, Members)!, null, 2, TimeSpan.FromMinutes(3))
            : type.GetProperty(policy, Members)!.GetValue(null);
        Call(typeof(ActorSqliteScheduleStore).GetMethod("Initialize", Members)!, store,
            Name, "r1", "* * * * *", zone, snapshot, value, Activation);
    }

    private static ActorSqliteScheduleRecovery Begin(ActorSqliteScheduleStore store, DateTimeOffset cutoff, object? snapshot) =>
        Assert.IsType<ActorSqliteScheduleRecovery>(Call(typeof(ActorSqliteScheduleStore).GetMethod("BeginRecovery", Members)!,
            store, Name, snapshot, cutoff));

    private static object Rules(int offset)
    {
        var transitionType = Core("ScheduleOffsetTransition");
        var transitions = Array.CreateInstance(transitionType, 1);
        transitions.SetValue(New(transitionType, Activation.AddDays(-10), offset), 0);
        var zoneType = Core("ScheduleZoneData");
        var zones = Array.CreateInstance(zoneType, 1);
        zones.SetValue(New(zoneType, "Example/Zone", Activation.AddDays(10), transitions), 0);
        return New(Core("ScheduleRuleSnapshot"), "2026c", zones, Array.Empty<KeyValuePair<string, string>>());
    }

    private static ActorSqliteScheduleRecovery Scan(ActorSqliteScheduleStore store, DateTimeOffset? cutoff = null)
    {
        var scan = store.BeginRecovery(Name, null, cutoff ?? Cutoff);
        while (!scan.Advance(3)) { }
        return scan;
    }

    private static bool Commit(ActorSqliteScheduleStore store, ActorSqliteScheduleRecovery scan,
        ActorSqliteRetryPolicy? retry = null, CancellationToken cancellationToken = default) =>
        Assert.IsType<bool>(Call(typeof(ActorSqliteScheduleStore).GetMethod("CommitRecovery", Members)!
            .MakeGenericMethod(typeof(long), typeof(Unit)), store, scan, Route(), 17L, retry, cancellationToken));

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
            "Demo.Orders", Target, Implementation, input, result);
    }

    private static byte[] Metadata()
    {
        var route = Route();
        return Assert.IsType<ReadOnlyMemory<byte>>(route.GetType().GetProperty("ContractMetadata", Members)!.GetValue(route)).ToArray();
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

    private sealed record Occurrence(string App, string Name, string Revision, long Ticks, string Invocation);

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-schedule-commit-");

        internal StoreFile()
        {
            using var connection = ActorSqliteDatabase.OpenAndBind(Path, App);
        }

        internal string DirectoryPath => directory.FullName;
        internal string Path => System.IO.Path.Combine(DirectoryPath, "actors.db");
        internal ActorSqliteScheduleStore Store => new(Path, App);
        internal long Version => Scalar("PRAGMA user_version");
        internal long Count(string table) => Scalar($"SELECT count(*) FROM {table}");

        internal Occurrence[] Occurrences()
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT application_id, name, revision, scheduled_utc_ticks, invocation_id
                FROM actor_schedule_occurrences ORDER BY scheduled_utc_ticks
                """;
            using var reader = command.ExecuteReader();
            var rows = new List<Occurrence>();
            while (reader.Read())
                rows.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt64(3), reader.GetString(4)));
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
