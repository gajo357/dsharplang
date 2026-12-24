using System.Diagnostics;
using System.Reflection;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteTargetedOwnershipTests
{
    private const string App = "ownership-app";
    private const string RestartDirectory = "DSHARP_SQLITE_TARGETED_OWNERSHIP_RESTART_DIRECTORY";
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(10);
    private static readonly Assembly Core = typeof(DSharp.Runtime.IActorDispatcher).Assembly;

    [Fact]
    public async Task OneConnectionClaimsTheIntakeRowAndAnIndependentClaimCanProgress()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var intake = Intake(file.Path, clock);
        var id = Submit(intake, "contended");
        using (var database = ActorSqliteDatabase.OpenBound(file.Path, App))
            Assert.Equal(4L, Scalar(database, "PRAGMA user_version"));

        var first = intake.OpenOwnership(Period);
        var second = Intake(file.Path, clock).OpenOwnership(Period);
        var independent = Submit(intake, "independent");
        using var barrier = new Barrier(2);
        Task<ActorSqliteClaim?> Compete(ActorSqliteTargetedOwnership store) => Task.Run(() =>
        {
            Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(10)));
            return store.Claim(id);
        });
        var results = await Task.WhenAll(Compete(first), Compete(second)).WaitAsync(TimeSpan.FromSeconds(25));
        var winner = Assert.Single(results.OfType<ActorSqliteClaim>());
        Assert.Single(results, claim => claim is null);
        Assert.Equal(id, winner.Work.InvocationId);
        Assert.Equal("contended", winner.Work.SubmissionId);
        Assert.Equal("public-target", winner.Work.RequestedActorId);
        Assert.Equal("pinned-default", winner.Work.SelectedActorId);
        Assert.Equal("{}"u8.ToArray(), winner.Work.Payload);
        Assert.Equal(new byte[] { 1, 2 }, winner.Work.Contract);
        Assert.Equal(Start.Add(Period).UtcTicks, winner.Lease.UntilUtcTicks);
        Assert.Equal(winner.Lease, second.ObserveRunning(id));
        Assert.Equal(id, Submit(intake, "contended", static () => throw new InvalidOperationException("Retained work must stay pinned.")));

        // Hold work after claiming. A separate connection can claim another row
        // while the first attempt still owns its lease.
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = Task.Run(async () =>
        {
            started.SetResult();
            await release.Task;
        });
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.NotNull(await Task.Run(() => second.Claim(independent)).WaitAsync(TimeSpan.FromSeconds(10)));
        }
        finally { release.TrySetResult(); }
        await running;

        using var reopened = ActorSqliteDatabase.OpenAndBind(file.Path, App);
        Assert.Equal(5L, Scalar(reopened, "PRAGMA user_version"));
        Assert.Equal(1L, Scalar(reopened, "SELECT COUNT(*) FROM actor_attempts WHERE invocation_id = $id", id));
        Assert.Equal(winner.Lease.AttemptId, Scalar(reopened, "SELECT attempt_id FROM actor_invocation_lifecycle WHERE invocation_id = $id", id));
        Assert.Equal(winner.Lease.Token, Scalar(reopened, "SELECT token_id FROM actor_invocation_lifecycle WHERE invocation_id = $id", id));
    }

    [Fact]
    public async Task RenewalWinsAgainstAnOldExpiryObservationAndEqualityExpiresTheNewLease()
    {
        using var file = new ActorFile();
        using var release = new ManualResetEventSlim();
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var clock = new Clock();
        var id = Submit(Intake(file.Path, clock), "race");
        var owner = Intake(file.Path, clock).OpenOwnership(Period);
        var recovery = Intake(file.Path, clock).OpenOwnership(Period);
        var original = Assert.IsType<ActorSqliteClaim>(owner.Claim(id)).Lease;
        Assert.Null(owner.Renew(original));
        Assert.Null(owner.Renew(original with { Token = "wrong-token" }));

        var beforeExpiry = original.UntilUtcTicks - 1;
        clock.Set(beforeExpiry);
        clock.BeforeReturningNextSample(() =>
        {
            reading.SetResult();
            Assert.True(release.Wait(TimeSpan.FromSeconds(10)));
        });
        var renewing = Task.Run(() => owner.Renew(original));
        Task<bool> recovering;
        try
        {
            await reading.Task.WaitAsync(TimeSpan.FromSeconds(10));
            clock.Set(original.UntilUtcTicks);
            var recoveryStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            recovering = Task.Run(() =>
            {
                recoveryStarted.SetResult();
                return recovery.RecoverExpired(original, TimeSpan.Zero);
            });
            await recoveryStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(recovering.IsCompleted);
        }
        finally { release.Set(); }
        var extended = Assert.IsType<ActorSqliteLease>(await renewing.WaitAsync(TimeSpan.FromSeconds(15)));
        Assert.Equal(beforeExpiry + Period.Ticks, extended.UntilUtcTicks);
        Assert.False(await recovering.WaitAsync(TimeSpan.FromSeconds(15)));
        Assert.Equal(extended, recovery.ObserveRunning(id));

        clock.Set(extended.UntilUtcTicks);
        Assert.Null(owner.Renew(extended));
        Assert.False(recovery.RecoverExpired(original));
        Assert.True(recovery.RecoverExpired(extended));
        Assert.False(recovery.RecoverExpired(extended, TimeSpan.Zero));
        Assert.Null(recovery.Claim(id));
        using var database = ActorSqliteDatabase.OpenBound(file.Path, App);
        Assert.Equal("failed_lease_expired", Scalar(database, "SELECT state FROM actor_invocation_lifecycle WHERE invocation_id = $id", id));
        Assert.Equal(extended.AttemptId, Scalar(database, "SELECT attempt_id FROM actor_invocation_lifecycle WHERE invocation_id = $id", id));
        Assert.Equal(0L, Scalar(database, "SELECT COUNT(*) FROM actor_attempt_exits WHERE invocation_id = $id", id));
    }

    [Fact]
    public void DefiniteRollbackAndLostClaimReplyNeverGrantAnUnverifiedOwner()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var id = Submit(Intake(file.Path, clock), "uncertain");
        var store = new ActorSqliteTargetedOwnership(file.Path, App, Period, clock, () => throw new IOException("lost reply"));
        using (var database = ActorSqliteDatabase.OpenBound(file.Path, App))
        {
            Execute(database, """
                CREATE TRIGGER stop_claim BEFORE UPDATE ON actor_invocation_lifecycle
                WHEN NEW.state = 'running' BEGIN SELECT RAISE(ABORT, 'stop claim'); END
                """);
            Assert.Throws<SqliteException>(() => store.Claim(id));
            Assert.Equal(0L, Scalar(database, "SELECT COUNT(*) FROM actor_attempts WHERE invocation_id = $id", id));
            Assert.Equal(DBNull.Value, Scalar(database, "SELECT last_utc_ticks FROM actor_ownership_clock"));
            Execute(database, "DROP TRIGGER stop_claim");
        }

        var lost = Assert.Throws<ActorSqliteClaimUncertainException>(() => store.Claim(id));
        var reopened = Intake(file.Path, clock).OpenOwnership(Period);
        Assert.Null(reopened.Claim(id));
        var reconciled = Assert.IsType<ActorSqliteClaim>(reopened.ReconcileClaim(lost));
        Assert.Equal(id, reconciled.Work.InvocationId);
        Assert.Equal(lost.Candidate, reconciled.Lease);
        clock.Set(reconciled.Lease.UntilUtcTicks);
        Assert.Null(reopened.ReconcileClaim(lost));
        Assert.True(reopened.RecoverExpired(reconciled.Lease, TimeSpan.Zero));
        var replacement = Assert.IsType<ActorSqliteClaim>(reopened.Claim(id));
        Assert.NotEqual(reconciled.Lease.AttemptId, replacement.Lease.AttemptId);
        Assert.NotEqual(reconciled.Lease.Token, replacement.Lease.Token);
        Assert.Null(reopened.ReconcileClaim(lost));
        Assert.Null(reopened.Renew(reconciled.Lease));
    }

    [Fact]
    public void CommittedClaimSurvivesAProcessExitAndReclaimKeepsThePinnedWork()
    {
        if (Environment.GetEnvironmentVariable(RestartDirectory) is { } childDirectory)
        {
            var childPath = Path.Combine(childDirectory, "actor.db");
            using (ActorSqliteDatabase.OpenAndBind(childPath, App)) { }
            var childClock = new Clock();
            var childId = Submit(Intake(childPath, childClock), "restart");
            // #61's first adapter rejects explicit keys. Set an opaque key only
            // as a schema-level fixture to verify that this transition preserves one.
            using (var database = ActorSqliteDatabase.OpenBound(childPath, App))
                Execute(database, "UPDATE actor_invocations SET target_key = x'0002FF' WHERE invocation_id = $id", childId);
            File.WriteAllText(Path.Combine(childDirectory, "invocation"), childId);
            using var never = new ManualResetEventSlim();
            var child = new ActorSqliteTargetedOwnership(childPath, App, Period, childClock, () =>
            {
                File.WriteAllText(Path.Combine(childDirectory, "committed"), "ready");
                Assert.False(never.Wait(TimeSpan.FromSeconds(40)));
            });
            child.Claim(childId);
            throw new InvalidOperationException("The writer must stop before returning its claim.");
        }

        using var file = new ActorFile(bind: false);
        StopWriterAfterCommit(file.DirectoryPath);
        var id = File.ReadAllText(Path.Combine(file.DirectoryPath, "invocation"));
        var clock = new Clock();
        var store = Intake(file.Path, clock).OpenOwnership(Period);
        var expired = Assert.IsType<ActorSqliteLease>(store.ObserveRunning(id));
        clock.Set(Start.UtcTicks - 1);
        Assert.Throws<InvalidOperationException>(() => store.RecoverExpired(expired, TimeSpan.Zero));
        Assert.Equal(expired, store.ObserveRunning(id));

        clock.Set(expired.UntilUtcTicks);
        var delay = TimeSpan.FromSeconds(2);
        Assert.True(store.RecoverExpired(expired, delay));
        Assert.Null(store.Claim(id));
        clock.Set(expired.UntilUtcTicks + delay.Ticks);
        var fresh = Assert.IsType<ActorSqliteClaim>(store.Claim(id));
        Assert.Equal(id, fresh.Work.InvocationId);
        Assert.Equal("public-target", fresh.Work.RequestedActorId);
        Assert.Equal("pinned-default", fresh.Work.SelectedActorId);
        Assert.Equal(new byte[] { 0, 2, 255 }, fresh.Work.TargetKey);
        Assert.NotEqual(expired.AttemptId, fresh.Lease.AttemptId);
        Assert.NotEqual(expired.Token, fresh.Lease.Token);
        Assert.Null(store.Renew(expired));
        Assert.False(store.RecoverExpired(expired));
        using var reopened = ActorSqliteDatabase.OpenBound(file.Path, App);
        Assert.Equal(2L, Scalar(reopened, "SELECT COUNT(*) FROM actor_attempts WHERE invocation_id = $id", id));
        Assert.Equal(expired.Token, Scalar(reopened, "SELECT token_id FROM actor_attempt_recoveries WHERE invocation_id = $id AND kind = 'lease_expired'", id));
        Assert.Equal(expired.UntilUtcTicks + delay.Ticks, Scalar(reopened, "SELECT eligible_at_utc_ticks FROM actor_attempt_recoveries WHERE invocation_id = $id", id));
    }

    [Fact]
    public void ClockAndApplicationFailuresLeaveOwnershipUnchanged()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var intake = Intake(file.Path, clock);
        var id = Submit(intake, "bounds");
        Assert.Throws<ArgumentOutOfRangeException>(() => intake.OpenOwnership(TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => intake.OpenOwnership(TimeSpan.MaxValue));
        Assert.Throws<InvalidOperationException>(() => new ActorSqliteTargetedOwnership(file.Path, "wrong-app", Period, clock));
        var store = intake.OpenOwnership(Period);
        clock.Set(DateTimeOffset.MaxValue.UtcTicks);
        Assert.Throws<ArgumentOutOfRangeException>(() => store.Claim(id));
        clock.Set(Start.UtcTicks);
        var lease = Assert.IsType<ActorSqliteClaim>(store.Claim(id)).Lease;
        var child = Submit(intake, "child-while-owned", parent: lease);
        Assert.Equal(lease.AttemptId, ActorSqlitePinnedWorkReader.Read(file.Path, App, child)!.ParentAttemptId);
        clock.Set(lease.UntilUtcTicks);
        Assert.Null(store.Renew(lease));
        clock.Set(lease.UntilUtcTicks - 1);
        Assert.Throws<InvalidOperationException>(() => intake.OpenOwnership(Period).Renew(lease));
        var detached = Assert.Throws<TargetInvocationException>(() => Submit(intake, "detached-after-rollback")).InnerException!;
        Assert.Contains("StoreUnavailable", detached.Message);
        var rejected = Assert.Throws<TargetInvocationException>(() => Submit(intake, "child", parent: lease)).InnerException!;
        Assert.Contains("StoreUnavailable", rejected.Message);
        Assert.Equal(lease, store.ObserveRunning(id));
        using var database = ActorSqliteDatabase.OpenBound(file.Path, App);
        Assert.Equal(1L, Scalar(database, "SELECT COUNT(*) FROM actor_attempts"));
        Assert.Equal(2L, Scalar(database, "SELECT COUNT(*) FROM actor_invocations"));
        Assert.Equal(lease.UntilUtcTicks, Scalar(database, "SELECT last_utc_ticks FROM actor_ownership_clock"));
    }

    [Fact]
    public void ClockSetupRollsBackAndADeletedObservationCannotSilentlyResetTheClock()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var intake = Intake(file.Path, clock);
        var id = Submit(intake, "before-upgrade");
        using (var database = ActorSqliteDatabase.OpenBound(file.Path, App))
        {
            Execute(database, "CREATE TABLE actor_ownership_clock (conflict INTEGER)");
            Assert.Throws<SqliteException>(() => intake.OpenOwnership(Period));
            Assert.Equal(4L, Scalar(database, "PRAGMA user_version"));
            Assert.Equal(id, Scalar(database, "SELECT invocation_id FROM actor_invocations"));
            Execute(database, "DROP TABLE actor_ownership_clock");
        }

        var ownership = intake.OpenOwnership(Period);
        Assert.NotNull(ownership.Claim(id));
        using (var database = ActorSqliteDatabase.OpenBound(file.Path, App))
            Execute(database, "DELETE FROM actor_ownership_clock");
        Assert.Throws<InvalidOperationException>(() => intake.OpenOwnership(Period));
        Assert.Throws<InvalidOperationException>(() => ownership.ObserveRunning(id));
    }

    private static ActorSqliteTargetedIntake Intake(string path, Clock clock) => new(path, App, TimeSpan.FromDays(1), clock);

    // Exercise the landed admission path without widening assembly access.
    private static string Submit(ActorSqliteTargetedIntake intake, string id, Func<string?>? selection = null, ActorSqliteLease? parent = null)
    {
        var operation = Enum.Parse(Core.GetType("DSharp.Runtime.TargetedOperation", true)!, parent is null ? "Dispatch" : "Invoke");
        var request = Activator.CreateInstance(Core.GetType("DSharp.Runtime.TargetedRequest", true)!, App, id, operation,
            "public-target", "{}"u8.ToArray(), new byte[] { 1, 2 }, Array.Empty<byte>(), parent?.InvocationId, parent?.AttemptId)!;
        var fence = parent is null ? null : Activator.CreateInstance(Core.GetType("DSharp.Runtime.TargetedParentFence", true)!,
            parent.InvocationId, parent.AttemptId, parent.Token);
        Func<string?> select = selection ?? (static () => "pinned-default");
        var result = typeof(ActorSqliteTargetedIntake).GetMethod("Accept")!.Invoke(intake, [request, select, fence]);
        return Assert.IsType<Guid>(result).ToString("D");
    }

    private static void StopWriterAfterCommit(string directory)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("vstest");
        start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        start.ArgumentList.Add($"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteTargetedOwnershipTests).FullName}.{nameof(CommittedClaimSurvivesAProcessExitAndReclaimKeepsThePinnedWork)}");
        start.Environment[RestartDirectory] = directory;
        using var child = Process.Start(start)!;
        var stdout = child.StandardOutput.ReadToEndAsync();
        var stderr = child.StandardError.ReadToEndAsync();
        var marker = Path.Combine(directory, "committed");
        try { SpinWait.SpinUntil(() => File.Exists(marker) || child.HasExited, TimeSpan.FromSeconds(30)); }
        finally
        {
            if (!child.HasExited) child.Kill(entireProcessTree: true);
            child.WaitForExit();
        }
        Assert.True(File.Exists(marker), stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
    }

    private static object? Scalar(SqliteConnection connection, string sql, string? id = null)
    {
        using var command = Command(connection, sql, id);
        return command.ExecuteScalar();
    }

    private static void Execute(SqliteConnection connection, string sql, string? id = null)
    {
        using var command = Command(connection, sql, id);
        command.ExecuteNonQuery();
    }

    private static SqliteCommand Command(SqliteConnection connection, string sql, string? id)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        if (id is not null) command.Parameters.AddWithValue("$id", id);
        return command;
    }

    private sealed class Clock : TimeProvider
    {
        private long ticks = Start.UtcTicks;
        private Action? nextRead;
        internal void Set(long value) => Interlocked.Exchange(ref ticks, value);
        internal void BeforeReturningNextSample(Action action) => Interlocked.Exchange(ref nextRead, action);
        public override DateTimeOffset GetUtcNow()
        {
            var value = Interlocked.Read(ref ticks);
            Interlocked.Exchange(ref nextRead, null)?.Invoke();
            return new DateTimeOffset(value, TimeSpan.Zero);
        }
    }

    private sealed class ActorFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-sqlite-ownership-");
        internal string DirectoryPath => directory.FullName;
        internal string Path => System.IO.Path.Combine(DirectoryPath, "actor.db");

        internal ActorFile(bool bind = true)
        {
            if (bind) using (ActorSqliteDatabase.OpenAndBind(Path, App)) { }
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
