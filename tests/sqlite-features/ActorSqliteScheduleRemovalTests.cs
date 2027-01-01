using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteScheduleRemovalTests
{
    private const string Application = "schedule-removal-app";
    private const string Name = "nightly";
    private const string ChildDirectory = "DSHARP_SQLITE_SCHEDULE_REMOVAL_CHILD_DIRECTORY";
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly DateTimeOffset Start = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset QueuedAt = Start.AddMinutes(2);
    private static readonly DateTimeOffset Removal = Start.AddMinutes(4);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(45);

    [Fact]
    public void RemovalPreservesQueueWorkAndFencesBothRecoveryAndRevisionHandoff()
    {
        using var file = new StoreFile();
        Initialize(file.Store, "first", Start);
        Assert.True(Commit(file.Store, Complete(file.Store, QueuedAt)));
        var retainedInvocation = file.QueuedInvocation;
        var recovery = Complete(file.Store, Removal);
        Assert.False(file.Store.Deactivate(Name, "first", QueuedAt.AddTicks(-1)));
        Assert.Throws<ArgumentException>(() =>
            file.Store.Deactivate(Name, "first", Removal.ToOffset(TimeSpan.FromHours(1))));

        Assert.True(file.Store.Deactivate(Name, "first", Removal));
        AssertInactive(file);
        Assert.Equal(retainedInvocation, file.QueuedInvocation);
        Assert.False(file.Store.Deactivate(Name, "first", Removal));
        Assert.False(Commit(file.Store, recovery));
        Assert.False(Activate(file.Store, recovery));
        Assert.Throws<InvalidOperationException>(() => Complete(file.Store, Removal.AddMinutes(1)));

        var owners = new ActorSqliteTargetedOwnership(file.Path, Application, TimeSpan.FromSeconds(10), new Clock(Removal));
        Assert.IsType<ActorSqliteClaim>(owners.Claim(retainedInvocation));
    }

    [Fact]
    public void ReusingANameRequiresAFreshIdentityAtOrAfterItsFinalizedBoundary()
    {
        using var file = new StoreFile();
        Initialize(file.Store, "first", Start);
        Assert.True(file.Store.Deactivate(Name, "first", Removal));
        Assert.Throws<InvalidOperationException>(() => Initialize(file.Store, "first", Removal));
        Assert.Throws<InvalidOperationException>(() => Initialize(file.Store, "second", Removal.AddTicks(-1)));
        Assert.Null(file.Store.Read(Name));
        Assert.Equal(0, file.Count("actor_schedule_occurrences"));

        Initialize(file.Store, "second", Removal);
        Assert.Equal(("second", Removal, 0L), Active(file.Store));
        Assert.False(file.Store.Deactivate(Name, "first", Removal.AddMinutes(1)));
        Assert.True(Commit(file.Store, Complete(file.Store, Removal)));
        Assert.Equal(0, file.Count("actor_schedule_occurrences"));
        Assert.True(Commit(file.Store, Complete(file.Store, Removal.AddMinutes(1))));
        Assert.Equal("second", file.Scalar("SELECT revision FROM actor_schedule_occurrences"));
        Assert.Equal(Removal.AddMinutes(1).UtcTicks,
            file.Scalar("SELECT scheduled_utc_ticks FROM actor_schedule_occurrences"));
    }

    [Fact]
    public async Task AReplacementAndARemovalCannotBothRetireTheSameRevision()
    {
        using var file = new StoreFile();
        Initialize(file.Store, "first", Start);
        var recovery = Complete(file.Store, Removal);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Run(Func<bool> operation)
        {
            await start.Task;
            return await Task.Run(operation);
        }
        var competing = new[]
        {
            Run(() => file.Store.Deactivate(Name, "first", Removal)),
            Run(() => Activate(file.Store, recovery))
        };
        start.SetResult();
        var results = await Task.WhenAll(competing).WaitAsync(Deadline);
        Assert.Single(results, committed => committed);
        Assert.Equal(1, file.Count("actor_schedule_retired_revisions"));
        if (results[0])
        {
            Assert.Null(file.Store.Read(Name));
            Assert.Equal(0, file.Count("actor_invocations"));
        }
        else
        {
            Assert.Equal(("second", Removal, 0L), Active(file.Store));
            Assert.Equal(1, file.Count("actor_invocations"));
        }
    }

    [Fact]
    public void FailedDeleteAndCancellationRollBackTheInitialRemovalUpgrade()
    {
        using var file = new StoreFile();
        Initialize(file.Store, "first", Start);
        file.Execute("""
            CREATE TRIGGER refuse_removal BEFORE DELETE ON actor_schedule_state
            BEGIN SELECT RAISE(ABORT, 'removal refused'); END
            """);
        Assert.Contains("removal refused", Assert.Throws<SqliteException>(() =>
            file.Store.Deactivate(Name, "first", Removal)).Message);
        AssertInitialSchema();
        file.Execute("DROP TRIGGER refuse_removal");

        using var cancellation = new CancellationTokenSource();
        var cancelling = new ActorSqliteScheduleStore(file.Path, Application, beforeCommit: cancellation.Cancel);
        Assert.Throws<OperationCanceledException>(() =>
            cancelling.Deactivate(Name, "first", Removal, cancellation.Token));
        AssertInitialSchema();
        Assert.True(file.Store.Deactivate(Name, "first", Removal));
        Assert.Null(file.Store.Read(Name));
        Assert.Equal(0, file.Count("actor_schedule_occurrences"));

        void AssertInitialSchema()
        {
            Assert.Equal(("first", Start, 0L), Active(file.Store));
            Assert.Equal(8L, file.Scalar("PRAGMA user_version"));
            Assert.Equal(0L, file.Scalar("""
                SELECT count(*) FROM sqlite_master
                WHERE name IN ('actor_schedule_occurrences', 'actor_schedule_retired_revisions')
                """));
        }
    }

    [Fact]
    public Task DeathBeforeCommitKeepsActiveScheduleAndQueuedWork() => CrashAtCommit(after: false);

    [Fact]
    public Task DeathAfterCommitKeepsRetirementAndQueuedWork() => CrashAtCommit(after: true);

    private static async Task CrashAtCommit(bool after)
    {
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } directory)
        {
            void Pause()
            {
                File.WriteAllText(Path.Combine(directory, "paused"), "ready");
                using var stop = new ManualResetEventSlim();
                Assert.True(stop.Wait(TimeSpan.FromMinutes(1)), "Parent did not stop the writer.");
            }

            var writer = new ActorSqliteScheduleStore(Path.Combine(directory, "actors.db"), Application,
                beforeCommit: after ? null : Pause, afterCommit: after ? Pause : null);
            writer.Deactivate(Name, "first", Removal);
            throw new InvalidOperationException("The writer returned an acknowledgement.");
        }

        using var file = new StoreFile();
        Initialize(file.Store, "first", Start);
        Assert.True(Commit(file.Store, Complete(file.Store, QueuedAt)));
        var retainedInvocation = file.QueuedInvocation;
        var testName = after ? nameof(DeathAfterCommitKeepsRetirementAndQueuedWork)
            : nameof(DeathBeforeCommitKeepsActiveScheduleAndQueuedWork);
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "vstest", typeof(ActorSqliteScheduleRemovalTests).Assembly.Location,
                $"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteScheduleRemovalTests).FullName}.{testName}" }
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
        if (!after)
        {
            Assert.Equal(("first", QueuedAt, 1L), Active(file.Store));
            Assert.Equal(9L, file.Scalar("PRAGMA user_version"));
            Assert.True(file.Store.Deactivate(Name, "first", Removal));
        }
        AssertInactive(file);
        Assert.Equal(retainedInvocation, file.QueuedInvocation);
    }

    private static (string Revision, DateTimeOffset Progress, long Discards) Active(ActorSqliteScheduleStore store)
    {
        var state = Assert.IsType<ActorSqliteScheduleState>(store.Read(Name));
        return (state.Definition.Revision, state.Progress, state.DiscardedCount);
    }

    private static void AssertInactive(StoreFile file)
    {
        Assert.Null(file.Store.Read(Name));
        Assert.Equal(10L, file.Scalar("PRAGMA user_version"));
        Assert.Equal(1, file.Count("actor_invocations"));
        Assert.Equal(1, file.Count("actor_schedule_retired_revisions"));
        Assert.Equal("first", file.Scalar("SELECT revision FROM actor_schedule_retired_revisions"));
        Assert.Equal(Removal.UtcTicks, file.Scalar("SELECT finalized_utc_ticks FROM actor_schedule_retired_revisions"));
        Assert.Equal(1L, file.Scalar("SELECT discarded_count FROM actor_schedule_retired_revisions"));
        Assert.Equal("first", file.Scalar("SELECT revision FROM actor_schedule_occurrences"));
        Assert.Equal(QueuedAt.UtcTicks, file.Scalar("SELECT scheduled_utc_ticks FROM actor_schedule_occurrences"));
    }

    private static void Initialize(ActorSqliteScheduleStore store, string revision, DateTimeOffset boundary) =>
        Call(typeof(ActorSqliteScheduleStore).GetMethod("Initialize", Members)!, store,
            Name, revision, "* * * * *", null, null, Policy(), boundary);

    private static ActorSqliteScheduleRecovery Complete(ActorSqliteScheduleStore store, DateTimeOffset cutoff)
    {
        var scan = Assert.IsType<ActorSqliteScheduleRecovery>(Call(
            typeof(ActorSqliteScheduleStore).GetMethod("BeginRecovery", Members)!, store, Name, null, cutoff));
        while (!scan.Advance(3)) { }
        return scan;
    }

    private static bool Commit(ActorSqliteScheduleStore store, ActorSqliteScheduleRecovery scan) =>
        Assert.IsType<bool>(Call(typeof(ActorSqliteScheduleStore).GetMethod("CommitRecovery", Members)!
            .MakeGenericMethod(typeof(long), typeof(Unit)), store, scan, Route(), 42L, null, CancellationToken.None));

    private static bool Activate(ActorSqliteScheduleStore store, ActorSqliteScheduleRecovery scan) =>
        Assert.IsType<bool>(Call(typeof(ActorSqliteScheduleStore).GetMethod("ActivateRevision", Members)!
            .MakeGenericMethod(typeof(long), typeof(Unit)), store, scan,
            "second", "* * * * *", null, null, Policy(), Route(), 42L, null, CancellationToken.None));

    private static object Policy() => Core("ScheduleRecoveryPolicy").GetProperty("RunOnce", Members)!.GetValue(null)!;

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
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-schedule-removal-");

        internal StoreFile()
        {
            using var connection = ActorSqliteDatabase.OpenAndBind(Path, Application);
        }

        internal string DirectoryPath => directory.FullName;
        internal string Path => System.IO.Path.Combine(DirectoryPath, "actors.db");
        internal ActorSqliteScheduleStore Store => new(Path, Application);
        internal string QueuedInvocation => Assert.IsType<string>(Scalar("SELECT invocation_id FROM actor_schedule_occurrences"));
        internal long Count(string table) => Assert.IsType<long>(Scalar($"SELECT count(*) FROM {table}"));

        internal object? Scalar(string sql)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, Application);
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar();
        }

        internal void Execute(string sql)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, Application);
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
