using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteFollowUpTests
{
    private const string App = "follow-up-app";
    private const string Target = "orders";
    private const string Selected = "orders.default";
    private const string ChildDirectory = "DSHARP_SQLITE_FOLLOW_UP_CHILD_DIRECTORY";
    private const BindingFlags AllMembers = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);
    private static readonly Assembly Core = typeof(DSharp.Runtime.IActorDispatcher).Assembly;

    [Fact]
    public void CommitsWithExactReuseAndPinsNewFollowUpPolicy()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var retry = new ActorSqliteRetryPolicy(3, TimeSpan.FromSeconds(2), true);
        var intake = new ActorSqliteTargetedIntake(file.Path, App, TimeSpan.FromDays(1), clock,
            retryPolicies: new Dictionary<string, ActorSqliteRetryPolicy> { [Target] = retry });
        intake.ValidateReady(App);
        var owner = intake.OpenOwnership(Period);
        var lease = ClaimParent(intake, owner);
        var retained = Accept(intake, "retained");
        var child = Guid.NewGuid();

        Assert.True(Complete(owner, lease, 11, FollowUp("retained", retained), FollowUp("new", child)));
        var reopened = file.Open(clock);
        Assert.Equal("11", Outcome(reopened, lease));
        Assert.Null(reopened.Claim(lease.InvocationId));
        Assert.Equal(3, file.Count("actor_invocations"));
        var pinned = Assert.IsType<ActorSqliteClaim>(reopened.Claim(child.ToString("D")));
        Assert.Equal(Target, pinned.Work.RequestedActorId);
        Assert.Equal(Selected, pinned.Work.SelectedActorId);
        Assert.Equal("dispatch", pinned.Work.Operation);
        Assert.Null(pinned.Work.ParentInvocationId);
        Assert.Equal(3L, file.ReadLong("SELECT max_attempts FROM actor_invocation_retry_policies " +
            "WHERE invocation_id = (SELECT invocation_id FROM actor_invocations WHERE submission_id = 'new')"));
        Assert.NotNull(reopened.Claim(retained.ToString("D")));
        Assert.False(Complete(reopened, lease, 22, FollowUp("new", child)));
        Assert.Equal(3, file.Count("actor_invocations"));
    }

    [Theory]
    [InlineData("payload")]
    [InlineData("pin")]
    [InlineData("retained invocation")]
    [InlineData("invocation collision")]
    [InlineData("self")]
    public void RollsBackAnEarlierInsertWhenALaterTargetedFollowUpConflicts(string conflict)
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var intake = file.Intake(clock);
        var owner = intake.OpenOwnership(Period);
        var lease = ClaimParent(intake, owner);
        var retained = Accept(intake, "retained");
        var first = Guid.NewGuid();
        var later = conflict switch
        {
            "payload" => FollowUp("retained", retained, amount: 2),
            "pin" => FollowUp("retained", retained, selected: "orders.other"),
            "retained invocation" => FollowUp("retained", Guid.NewGuid()),
            "invocation collision" => FollowUp("fresh", retained),
            "self" => FollowUp("parent", Guid.Parse(lease.InvocationId)),
            _ => throw new ArgumentOutOfRangeException(nameof(conflict))
        };

        var error = Assert.ThrowsAny<Exception>(() => Complete(owner, lease, 31, FollowUp("first", first), later));
        Assert.Equal("DSharp.Runtime.TargetedIntakeException", error.GetType().FullName);
        Assert.Equal("Conflict", Property(error, "Problem").ToString());
        var reopened = file.Open(clock);
        Assert.Null(reopened.ReadExit(lease));
        Assert.Equal(lease, reopened.ObserveRunning(lease.InvocationId));
        Assert.Null(reopened.Claim(first.ToString("D")));
        Assert.Equal(2, file.Count("actor_submissions"));
        Assert.True(Complete(reopened, lease, 32, FollowUp("first", first)));
        Assert.Equal("32", Outcome(reopened, lease));
        Assert.NotNull(reopened.Claim(first.ToString("D")));
    }

    [Fact]
    public void RollsBackTheExitAndAllEarlierWritesAfterAnInsertFailure()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var intake = file.Intake(clock);
        var owner = intake.OpenOwnership(Period);
        var lease = ClaimParent(intake, owner);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        file.Execute("""
            CREATE TRIGGER reject_follow_up BEFORE INSERT ON actor_invocation_lifecycle
            WHEN (SELECT submission_id FROM actor_invocations
                  WHERE application_id = NEW.application_id AND invocation_id = NEW.invocation_id) = 'second'
            BEGIN SELECT RAISE(ABORT, 'fixture insert failure'); END;
            """);
        var batch = new[] { FollowUp("first", first), FollowUp("second", second) };

        var error = Assert.Throws<SqliteException>(() => Complete(owner, lease, 31, batch));
        Assert.Equal(19, error.SqliteErrorCode);
        var reopened = file.Open(clock);
        Assert.Null(reopened.ReadExit(lease));
        Assert.Equal(lease, reopened.ObserveRunning(lease.InvocationId));
        Assert.Equal(1, file.Count("actor_submissions"));
        Assert.Null(reopened.Claim(first.ToString("D")));
        Assert.Null(reopened.Claim(second.ToString("D")));

        file.Execute("DROP TRIGGER reject_follow_up");
        Assert.True(Complete(reopened, lease, 32, batch));
        Assert.Equal("32", Outcome(reopened, lease));
        Assert.NotNull(reopened.Claim(first.ToString("D")));
        Assert.NotNull(reopened.Claim(second.ToString("D")));
    }

    [Fact]
    public void RejectsInvalidRequestsAndFencesStaleAndExpiredOwners()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var intake = file.Intake(clock);
        var owner = intake.OpenOwnership(Period);
        var lease = ClaimParent(intake, owner);
        var child = Guid.NewGuid();
        var valid = FollowUp("child", child);

        Assert.Throws<ArgumentException>(() => Complete(owner, lease, 1));
        Assert.Throws<ArgumentException>(() => Complete(owner, lease, 1, FollowUp("child", child, app: "different")));
        Assert.Throws<ArgumentException>(() => Complete(owner, lease, 1, FollowUp("child", child, options: [1])));
        Assert.False(Complete(owner, lease with { Token = "stale" }, 1, valid));
        clock.Set(lease.UntilUtcTicks);
        Assert.False(Complete(owner, lease, 2, valid));
        Assert.True(owner.RecoverExpired(lease, TimeSpan.Zero));
        var replacement = Assert.IsType<ActorSqliteClaim>(owner.Claim(lease.InvocationId)).Lease;
        Assert.False(Complete(owner, lease, 3, valid));
        Assert.Equal(1, file.Count("actor_invocations"));
        Assert.True(Complete(owner, replacement, 4, valid));
        Assert.Equal("4", Outcome(owner, replacement));
        Assert.NotNull(owner.Claim(child.ToString("D")));
    }

    [Fact]
    public void RecordsCancellationWithoutEnqueueingFollowUps()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var intake = file.Intake(clock);
        var owner = intake.OpenOwnership(Period);
        var lease = ClaimParent(intake, owner);
        file.Execute("UPDATE actor_invocation_lifecycle SET cancellation_requested = 1");
        var child = Guid.NewGuid();

        Assert.True(Complete(owner, lease, 1, FollowUp("child", child)));
        var reopened = file.Open(clock);
        Assert.Equal(ActorSqliteExitDisposition.Cancelled, reopened.ReadExit(lease)?.Disposition);
        Assert.Equal(1, file.Count("actor_submissions"));
        Assert.Null(reopened.Claim(child.ToString("D")));
    }

    [Fact]
    public Task ProcessDeathBeforeCommitLeavesNeitherEffect() => CrashAtCommit(afterCommit: false);

    [Fact]
    public Task ProcessDeathAfterCommitRetainsBothEffects() => CrashAtCommit(afterCommit: true);

    private static async Task CrashAtCommit(bool afterCommit)
    {
        var clock = new Clock();
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } directory)
        {
            var ids = File.ReadAllLines(Path.Combine(directory, "identities"));
            var child = Guid.Parse(ids[1]);
            var path = Path.Combine(directory, "actors.db");

            void Pause()
            {
                File.WriteAllText(Path.Combine(directory, "paused"), "ready");
                using var never = new ManualResetEventSlim();
                Assert.True(never.Wait(TimeSpan.FromSeconds(50)), "Parent did not stop the child.");
            }

            var writer = new ActorSqliteTargetedOwnership(path, App, Period, clock,
                beforeOutcomeCommit: afterCommit ? null : Pause, afterOutcomeCommit: afterCommit ? Pause : null);
            var owner = Assert.IsType<ActorSqliteLease>(writer.ObserveRunning(ids[0]));
            Complete(writer, owner, 70, FollowUp("child", child));
            throw new InvalidOperationException("The child returned an acknowledgement.");
        }

        using var file = new ActorFile();
        var intake = file.Intake(clock);
        var original = intake.OpenOwnership(Period);
        var lease = ClaimParent(intake, original);
        var invocation = Guid.NewGuid();
        File.WriteAllLines(Path.Combine(file.DirectoryPath, "identities"), [lease.InvocationId, invocation.ToString("D")]);
        var name = afterCommit ? nameof(ProcessDeathAfterCommitRetainsBothEffects) : nameof(ProcessDeathBeforeCommitLeavesNeitherEffect);
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "vstest", typeof(ActorSqliteFollowUpTests).Assembly.Location,
                $"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteFollowUpTests).FullName}.{name}" }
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

        var reopened = file.Open(clock);
        Assert.Equal(afterCommit ? 2 : 1, file.Count("actor_submissions"));
        if (!afterCommit)
        {
            Assert.Null(reopened.ReadExit(lease));
            Assert.Equal(lease, reopened.ObserveRunning(lease.InvocationId));
            Assert.Null(reopened.Claim(invocation.ToString("D")));
        }
        Assert.Equal(!afterCommit, Complete(reopened, lease, 71, FollowUp("child", invocation)));
        Assert.Equal(afterCommit ? "70" : "71", Outcome(reopened, lease));
        Assert.Equal(2, file.Count("actor_submissions"));
        Assert.NotNull(reopened.Claim(invocation.ToString("D")));
        Assert.Null(reopened.Claim(invocation.ToString("D")));
    }

    private static ActorSqliteLease ClaimParent(ActorSqliteTargetedIntake intake, ActorSqliteTargetedOwnership owner) =>
        Assert.IsType<ActorSqliteClaim>(owner.Claim(Accept(intake, "parent").ToString("D"))).Lease;

    private static Guid Accept(ActorSqliteTargetedIntake intake, string submission) =>
        Assert.IsType<Guid>(Call(typeof(ActorSqliteTargetedIntake).GetMethod("Accept")!, intake,
            [Request(submission, App, [], 1), (Func<string?>)(() => Selected), null]));

    private static object FollowUp(string submission, Guid id, string selected = Selected, string app = App,
        byte[]? options = null, long amount = 1) =>
        Construct(RuntimeType("TargetedFollowUp"), Request(submission, app, options ?? [], amount), id, selected);

    private static object Request(string submission, string app, byte[] options, long amount)
    {
        var fieldType = RuntimeType("JsonRecordField");
        var fields = Array.CreateInstance(fieldType, 1);
        fields.SetValue(Construct(fieldType, "amount", Enum.Parse(RuntimeType("JsonRecordFieldKind"), "Int64"),
            false, null, null), 0);
        var schema = Construct(RuntimeType("JsonScalarRecordSchema"), fields);
        var codec = RuntimeType("TargetedJsonContract`1").MakeGenericType(typeof(long));
        var input = Call(codec.GetMethod("Record", AllMembers)!, null,
            ["notice", schema, (Func<long, object?[]>)(value => [value])])!;
        var route = Construct(RuntimeType("TargetedIntakeRoute`2").MakeGenericType(typeof(long), typeof(long)),
            "Demo.Orders", Target, Selected, input, ResultContract());
        var metadata = Assert.IsType<ReadOnlyMemory<byte>>(Property(route, "ContractMetadata"));
        return Construct(RuntimeType("TargetedRequest"), app, submission,
            Enum.Parse(RuntimeType("TargetedOperation"), "Dispatch"), Target,
            Call(codec.GetMethod("Encode", AllMembers)!, input, [amount]), metadata.ToArray(), options, null, null);
    }

    private static object ResultContract() =>
        Call(RuntimeType("TargetedJsonContract`1").MakeGenericType(typeof(long)).GetMethod("Scalar", AllMembers)!,
            null, ["result", false])!;

    private static bool Complete(ActorSqliteTargetedOwnership owner, ActorSqliteLease lease, long value, params object[] followUps)
    {
        var batch = Array.CreateInstance(RuntimeType("TargetedFollowUp"), followUps.Length);
        followUps.CopyTo(batch, 0);
        var method = typeof(ActorSqliteTargetedOwnership).GetMethod("CompleteWithTargetedFollowUps", AllMembers)!;
        return Assert.IsType<bool>(Call(method.MakeGenericMethod(typeof(long)), owner, [lease, ResultContract(), value, batch]));
    }

    private static string Outcome(ActorSqliteTargetedOwnership owner, ActorSqliteLease lease)
    {
        var exit = Assert.IsType<ActorSqliteAttemptExit>(owner.ReadExit(lease));
        Assert.Equal(ActorSqliteExitDisposition.Completed, exit.Disposition);
        return Encoding.UTF8.GetString(Assert.IsType<byte[]>(Property(Property(exit, "Completion"), "Payload")));
    }

    private static Type RuntimeType(string name) => Core.GetType("DSharp.Runtime." + name, throwOnError: true)!;
    private static object Construct(Type type, params object?[] arguments) =>
        Activator.CreateInstance(type, AllMembers, null, arguments, null)!;
    private static object Property(object instance, string name) =>
        instance.GetType().GetProperty(name, AllMembers)!.GetValue(instance)!;

    private static object? Call(MethodInfo method, object? target, object?[] arguments)
    {
        try { return method.Invoke(target, arguments); }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private sealed class Clock : TimeProvider
    {
        private long ticks = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero).UtcTicks;
        internal void Set(long value) => Interlocked.Exchange(ref ticks, value);
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
    }

    private sealed class ActorFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-follow-ups-");
        internal string DirectoryPath => directory.FullName;
        internal string Path => System.IO.Path.Combine(DirectoryPath, "actors.db");
        internal ActorFile() => ActorSqliteDatabase.OpenAndBind(Path, App).Dispose();
        internal ActorSqliteTargetedIntake Intake(Clock clock) => new(Path, App, TimeSpan.FromDays(1), clock);
        internal ActorSqliteTargetedOwnership Open(Clock clock) => Intake(clock).OpenOwnership(Period);
        internal long Count(string table) => ReadLong("SELECT count(*) FROM " + table);
        internal long ReadLong(string sql) => Run(sql, command => Assert.IsType<long>(command.ExecuteScalar()));
        internal void Execute(string sql) => Run(sql, command => command.ExecuteNonQuery());
        private T Run<T>(string sql, Func<SqliteCommand, T> execute)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return execute(command);
        }
        public void Dispose() => directory.Delete(recursive: true);
    }
}
