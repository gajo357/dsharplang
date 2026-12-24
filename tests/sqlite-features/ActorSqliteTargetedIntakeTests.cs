using System.Reflection;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteTargetedIntakeTests
{
    private const string App = "intake-app";
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Horizon = TimeSpan.FromDays(2);
    private static readonly Assembly Core = typeof(DSharp.Runtime.IActorDispatcher).Assembly;

    [Fact]
    public void RequiresTheExistingApplicationBoundFileAndFiniteRetention()
    {
        using var file = new ActorFile();
        var store = Store(file.Path);
        store.ValidateReady(App);
        Assert.Throws<InvalidOperationException>(() => store.ValidateReady("another-app"));
        var absent = file.Path + ".absent";
        Assert.Throws<SqliteException>(() => Store(absent).ValidateReady(App));
        Assert.False(File.Exists(absent));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ActorSqliteTargetedIntake(file.Path, App, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ActorSqliteTargetedIntake(file.Path, App, TimeSpan.MaxValue));
    }

    [Fact]
    public async Task CommitsOnceAndReconcilesBeforeCurrentSelection()
    {
        using var file = new ActorFile();
        var selectionCount = 0;
        var store = Store(file.Path);
        using var start = new Barrier(2);
        Task<Guid> Submit() => Task.Run(() =>
        {
            Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(15)));
            return Accept(store, Request("same"), () =>
            {
                Interlocked.Increment(ref selectionCount);
                return "impl-v1";
            });
        });
        var submissions = await Task.WhenAll(Submit(), Submit()).WaitAsync(TimeSpan.FromSeconds(25));
        Assert.Equal(submissions[0], submissions[1]);
        Assert.Equal(1, selectionCount);
        Assert.Equal(Horizon, store.RetentionHorizon);
        var work = Assert.IsType<ActorSqlitePinnedWork>(ActorSqlitePinnedWorkReader.Read(file.Path, App, submissions[0].ToString("D")));
        Assert.Equal("same", work.SubmissionId);
        Assert.Equal("target-id", work.RequestedActorId);
        Assert.Equal("impl-v1", work.SelectedActorId);
        Assert.Equal("dispatch", work.Operation);
        Assert.Null(work.ParentInvocationId);
        Assert.Null(work.ParentAttemptId);
        Assert.Empty(work.Options);
        Assert.Equal("{}"u8.ToArray(), work.Payload);
        Assert.Equal(new byte[] { 1, 2 }, work.Contract);
        using var reopened = ActorSqliteDatabase.OpenBound(file.Path, App);
        Assert.Equal(1L, Scalar(reopened, "SELECT count(*) FROM actor_invocations"));
        Assert.Equal(1L, Scalar(reopened, "SELECT count(*) FROM actor_invocation_lifecycle WHERE state = 'eligible' AND eligibility_version = 0"));
        Assert.Equal(Now.UtcTicks, Scalar(reopened, "SELECT eligible_at_utc_ticks FROM actor_invocation_lifecycle"));
        Assert.Equal(submissions[0], Accept(Store(file.Path), Request("same"), MustNotSelect));
        Problem("Conflict", () => Accept(Store(file.Path), Request("same", payload: "{\"n\":3}"u8.ToArray()), MustNotSelect));
        Problem("Conflict", () => Accept(Store(file.Path), Request("same", contract: [1, 3]), MustNotSelect));
        Problem("Conflict", () => Accept(Store(file.Path), Request("same", target: "new-target"), MustNotSelect));
    }

    [Fact]
    public void RollsBackOnWriteFailureAndRecoversLostAcknowledgement()
    {
        using var file = new ActorFile();
        using (var database = ActorSqliteDatabase.OpenBound(file.Path, App))
        {
            Execute(database, """
                CREATE TRIGGER stop_intake BEFORE INSERT ON actor_invocation_lifecycle
                BEGIN SELECT raise(ABORT, 'private sqlite diagnostic'); END
                """);
            var failure = Problem("StoreUnavailable", () => Accept(Store(file.Path), Request("rolled-back"), () => "impl"));
            Assert.DoesNotContain("private sqlite diagnostic", failure.ToString());
            Assert.Equal(0L, Scalar(database, "SELECT count(*) FROM actor_submissions"));
            Assert.Equal(0L, Scalar(database, "SELECT count(*) FROM actor_invocations"));
            Assert.Equal(0L, Scalar(database, "SELECT count(*) FROM actor_invocation_lifecycle"));
            Execute(database, "DROP TRIGGER stop_intake");
        }

        Guid persisted = default;
        var interrupted = Store(file.Path, () =>
        {
            using var observer = ActorSqliteDatabase.OpenBound(file.Path, App);
            persisted = Guid.Parse(Assert.IsType<string>(Scalar(observer, "SELECT invocation_id FROM actor_invocations")));
            throw new IOException("private reply failure");
        });
        var lost = Problem("AcknowledgementUnknown", () => Accept(interrupted, Request("lost"), () => "gone-implementation"));
        Assert.DoesNotContain("private reply failure", lost.ToString());
        Assert.NotEqual(Guid.Empty, persisted);
        Assert.Equal(persisted, Accept(Store(file.Path), Request("lost"), MustNotSelect));
        Assert.Equal("gone-implementation", ActorSqlitePinnedWorkReader.Read(file.Path, App, persisted.ToString("D"))!.SelectedActorId);
        Assert.NotEqual(persisted, Accept(Store(file.Path), Request("rolled-back"), () => "replacement"));
    }

    [Fact]
    public void FencesAwaitedAncestryInTheAcceptanceTransaction()
    {
        using var file = new ActorFile();
        var store = Store(file.Path);
        var root = Accept(store, Request("root"), () => "impl").ToString("D");
        const string attempt = "attempt-id";
        using var database = ActorSqliteDatabase.OpenBound(file.Path, App);
        Execute(database, """
            INSERT INTO actor_attempts VALUES ($app, $invocation, 'attempt-id');
            UPDATE actor_invocation_lifecycle SET state = 'running', attempt_id = 'attempt-id', token_id = 'owner',
                 lease_until_utc_ticks = $lease WHERE application_id = $app AND invocation_id = $invocation;
            """, ("$app", App), ("$invocation", root), ("$lease", Now.UtcTicks + 1));

        var request = Request("child", parent: root, attempt: attempt);
        Problem("ParentNotOwned", () => Accept(store, request, () => "child-impl", Parent(root, attempt, "stale")));
        var child = Accept(store, request, () => "child-impl", Parent(root, attempt, "owner"));
        var row = ActorSqlitePinnedWorkReader.Read(file.Path, App, child.ToString("D"))!;
        Assert.Equal("invoke", row.Operation);
        Assert.Equal(root, row.ParentInvocationId);
        Assert.Equal(attempt, row.ParentAttemptId);
        Execute(database, "UPDATE actor_invocation_lifecycle SET lease_until_utc_ticks = $now WHERE invocation_id = $invocation",
            ("$now", Now.UtcTicks), ("$invocation", root));
        Problem("ParentNotOwned", () => Accept(store, Request("expired", parent: root, attempt: attempt),
            () => "child-impl", Parent(root, attempt, "owner")));
        Assert.Equal(child, Accept(store, request, MustNotSelect, Parent(root, attempt, "owner")));
        Problem("Conflict", () => Accept(store, Request("child"), MustNotSelect));
        Assert.Equal(2L, Scalar(database, "SELECT count(*) FROM actor_submissions"));
    }

    private static ActorSqliteTargetedIntake Store(string path, Action? afterCommit = null) => new(path, App, Horizon, new Clock(), afterCommit);
    private static string MustNotSelect() => throw new InvalidOperationException("A retained submission must be resolved before selection.");
    private static object Parent(string invocation, string attempt, string token) =>
        Activator.CreateInstance(Core.GetType("DSharp.Runtime.TargetedParentFence", true)!, invocation, attempt, token)!;

    // Keep the setup's assembly access boundary. The provider owns access to
    // these internal core request types, and this test invokes that actual seam.
    private static object Request(string id, string target = "target-id", byte[]? payload = null, byte[]? contract = null,
        string? parent = null, string? attempt = null)
    {
        var operation = Enum.Parse(Core.GetType("DSharp.Runtime.TargetedOperation", true)!, parent is null ? "Dispatch" : "Invoke");
        return Activator.CreateInstance(Core.GetType("DSharp.Runtime.TargetedRequest", true)!, App, id, operation, target,
            payload ?? "{}"u8.ToArray(), contract ?? [1, 2], Array.Empty<byte>(), parent, attempt)!;
    }

    private static Guid Accept(ActorSqliteTargetedIntake store, object request, Func<string?> select, object? parent = null) =>
        Assert.IsType<Guid>(typeof(ActorSqliteTargetedIntake).GetMethod("Accept")!.Invoke(store, [request, select, parent]));

    private static Exception Problem(string expected, Action submission)
    {
        var failure = Assert.Throws<TargetInvocationException>(submission).InnerException!;
        Assert.Equal(expected, failure.GetType().GetProperty("Problem", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(failure)!.ToString());
        return failure;
    }

    private static object? Scalar(SqliteConnection database, string sql)
    {
        using var command = database.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static void Execute(SqliteConnection database, string sql, params (string Name, object Value)[] parameters)
    {
        using var command = database.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        command.ExecuteNonQuery();
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ActorFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-targeted-intake-");
        internal string Path { get; }

        internal ActorFile()
        {
            Path = System.IO.Path.Combine(directory.FullName, "actor.db");
            using var database = ActorSqliteDatabase.OpenAndBind(Path, App);
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
