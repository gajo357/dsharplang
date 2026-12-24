using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteTargetedOutcomeTests
{
    private const string App = "outcome-app";
    private const string ChildDirectory = "DSHARP_SQLITE_OUTCOME_CHILD_DIRECTORY";
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 15, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(5);
    private static readonly Assembly Core = typeof(DSharp.Runtime.IActorDispatcher).Assembly;

    [Fact]
    public void CommitsExactScalarUnitRecordAndBusinessResultAcrossReopen()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var ownership = file.Open(clock);
        var unit = Contract<Unit>("Unit", "unit");
        var scalar = Contract<long>("Scalar", "scalar", false);
        var receipt = Schema("code", "Int64");
        var rejection = Schema("reason", "String");
        var record = Contract<long>("Record", "receipt", receipt, (Func<long, object?[]>)(value => [value]));
        var result = Contract<Answer>("Result", "answer", receipt, rejection,
            typeof(ActorSqliteTargetedOutcomeTests).GetMethod(nameof(ResultProjection), Static)!
                .MakeGenericMethod(RuntimeType("JsonScalarRecord")).CreateDelegate(
                    typeof(Func<,>).MakeGenericType(typeof(Answer), typeof(ValueTuple<,>).MakeGenericType(typeof(bool), RuntimeType("JsonScalarRecord")))));

        RoundTrip(unit, new Unit(), "unit", "{}");
        RoundTrip(scalar, 9_007_199_254_740_993L, "scalar", "9007199254740993");
        RoundTrip(record, 17L, "record", "{\"code\":17}");
        RoundTrip(result, new Answer(true, Record(receipt, 18L)), "success", "{\"case\":\"Success\",\"value\":{\"code\":18}}");
        RoundTrip(result, new Answer(false, Record(rejection, "declined")), "error", "{\"case\":\"Error\",\"value\":{\"reason\":\"declined\"}}");

        void RoundTrip<T>(object contract, T value, string submission, string expected)
        {
            var id = Submit<T>(file, clock, submission, contract);
            var lease = Assert.IsType<ActorSqliteClaim>(ownership.Claim(id)).Lease;
            var reopened = file.Open(clock);
            Assert.True(Complete(ownership, lease, contract, value));
            Assert.False(Complete(reopened, lease, contract, value));
            Assert.Null(reopened.Claim(id));
            var exit = Assert.IsType<ActorSqliteAttemptExit>(reopened.ReadExit(lease));
            Assert.Equal(ActorSqliteExitDisposition.Completed, exit.Disposition);
            Assert.Equal(id, exit.Work.InvocationId);
            Assert.Equal("requested", exit.Work.RequestedActorId);
            Assert.Equal("selected", exit.Work.SelectedActorId);
            Assert.Null(Property(exit, "Fault"));
            var completion = Property(exit, "Completion");
            Assert.Equal(expected, System.Text.Encoding.UTF8.GetString(Bytes(completion!, "Payload")));
            Assert.Equal(Bytes(Property(contract, "Metadata")!, "Bytes"), Bytes(completion!, "ContractMetadata"));
        }
    }

    [Fact]
    public void RejectsMismatchedContractAndStaleOwnersBeforeAnExitCanBeWritten()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var contract = Contract<long>("Scalar", "declared", false);
        var id = Submit<long>(file, clock, "late", contract);
        var first = file.Open(clock);
        var original = Assert.IsType<ActorSqliteClaim>(first.Claim(id)).Lease;
        var second = file.Open(clock);
        var wrong = Contract<long>("Scalar", "wrong", false);
        Assert.Throws<InvalidOperationException>(() => Complete(first, original, wrong, 1L));
        Assert.False(Complete(first, original with { Token = "wrong" }, contract, 2L));
        Assert.Equal(0L, file.Scalar("SELECT count(*) FROM actor_attempt_exits"));
        clock.Set(original.UntilUtcTicks);
        Assert.False(Complete(first, original, contract, 3L));
        Assert.True(second.RecoverExpired(original, TimeSpan.Zero));
        var replacement = Assert.IsType<ActorSqliteClaim>(second.Claim(id)).Lease;
        Assert.False(Complete(first, original, contract, 4L));
        clock.Set(replacement.UntilUtcTicks - 1);
        var renewed = Assert.IsType<ActorSqliteLease>(second.Renew(replacement));
        clock.Set(replacement.UntilUtcTicks);
        Assert.True(Complete(second, replacement, contract, 5L));
        Assert.Null(first.ReadExit(original));
        Assert.Equal("5"u8.ToArray(), Bytes(Property(second.ReadExit(renewed)!, "Completion")!, "Payload"));
        Assert.Equal(1L, file.Scalar("SELECT count(*) FROM actor_attempt_exits"));
    }

    [Fact]
    public async Task CompetingCompletionAndRecoveryLeaveOnePersistedWinner()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var contract = Contract<long>("Scalar", "scalar", false);
        var id = Submit<long>(file, clock, "contended", contract);
        using var release = new ManualResetEventSlim();
        var written = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner = file.Open(clock, before: () =>
        {
            written.SetResult();
            Assert.True(release.Wait(TimeSpan.FromSeconds(10)));
        });
        var observer = file.Open(clock);
        var lease = Assert.IsType<ActorSqliteClaim>(owner.Claim(id)).Lease;
        clock.Set(lease.UntilUtcTicks - 1);
        var completing = Task.Run(() => Complete(owner, lease, contract, 42L));
        Task<bool> recovering;
        try
        {
            await written.Task.WaitAsync(TimeSpan.FromSeconds(10));
            clock.Set(lease.UntilUtcTicks);
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            recovering = Task.Run(() =>
            {
                started.SetResult();
                return observer.RecoverExpired(lease, TimeSpan.Zero);
            });
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(recovering.IsCompleted);
        }
        finally { release.Set(); }
        Assert.True(await completing.WaitAsync(TimeSpan.FromSeconds(15)));
        Assert.False(await recovering.WaitAsync(TimeSpan.FromSeconds(15)));
        Assert.False(Complete(observer, lease, contract, 43L));
        Assert.Null(observer.Claim(id));
        var exit = Assert.IsType<ActorSqliteAttemptExit>(observer.ReadExit(lease));
        Assert.Equal(ActorSqliteExitDisposition.Completed, exit.Disposition);
        Assert.Equal("42"u8.ToArray(), Bytes(Property(exit, "Completion")!, "Payload"));
        Assert.Equal(1L, file.Scalar("SELECT count(*) FROM actor_attempt_exits"));
    }

    [Fact]
    public void RetainsPrimaryAndCleanupFaultsOrReleasesOwnershipForAnAuthorizedRetry()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var contract = Contract<long>("Scalar", "scalar", false);
        var id = Submit<long>(file, clock, "retry", contract);
        var owner = file.Open(clock);
        var lease = Assert.IsType<ActorSqliteClaim>(owner.Claim(id)).Lease;
        var origin = Guid.NewGuid();
        var delay = TimeSpan.FromSeconds(2);
        Assert.True(Report(owner, lease, origin, delay));
        Assert.Null(owner.Claim(id));
        Assert.Null(owner.ObserveRunning(id));
        clock.Set(Now.UtcTicks + delay.Ticks);
        var reopened = file.Open(clock);
        var replacement = Assert.IsType<ActorSqliteClaim>(reopened.Claim(id));
        Assert.NotEqual(lease.AttemptId, replacement.Lease.AttemptId);
        Assert.Equal("selected", replacement.Work.SelectedActorId);
        Assert.False(Report(owner, lease, origin, null));
        Assert.True(Report(reopened, replacement.Lease, origin, null));
        Assert.Null(reopened.Claim(id));
        var retry = Assert.IsType<ActorSqliteAttemptExit>(reopened.ReadExit(lease));
        Assert.Equal(ActorSqliteExitDisposition.Rescheduled, retry.Disposition);
        Assert.Equal(Now.UtcTicks + delay.Ticks, retry.EligibleAtUtcTicks);
        Assert.Null(reopened.ReadExit(lease with { Token = "wrong" }));
        var failure = Assert.IsType<ActorSqliteAttemptExit>(file.Open(clock).ReadExit(replacement.Lease));
        Assert.Equal(ActorSqliteExitDisposition.Failed, failure.Disposition);
        Assert.Equal(id, failure.Work.InvocationId);
        var fault = Property(failure, "Fault")!;
        Assert.Equal(origin, Property(fault, "OriginInvocationId"));
        var primary = Property(fault, "Primary")!;
        Assert.Equal("handle", Property(primary, "Classification"));
        Assert.Empty(Bytes(primary, "Diagnostic"));
        Assert.Empty(Bytes(primary, "Metadata"));
        var cleanup = Assert.Single((System.Collections.IEnumerable)Property(fault, "Cleanup")!);
        Assert.NotNull(cleanup);
        Assert.Equal("cleanup", Property(cleanup, "Classification"));
        Assert.Empty(Bytes(cleanup, "Diagnostic"));
        Assert.Equal(0L, file.Scalar("SELECT coalesce(sum(length(payload)), 0) FROM actor_attempt_exits"));
    }

    [Fact]
    public void KeepsACancelledInvocationTerminalWhileRecordingItsFencedExit()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var contract = Contract<long>("Scalar", "scalar", false);
        var id = Submit<long>(file, clock, "cancelled", contract);
        var owner = file.Open(clock);
        var lease = Assert.IsType<ActorSqliteClaim>(owner.Claim(id)).Lease;
        // #67 owns setting this marker through the cancellation adapter.
        file.Execute("UPDATE actor_invocation_lifecycle SET cancellation_requested = 1");
        Assert.True(Report(owner, lease, Guid.NewGuid(), TimeSpan.Zero));
        var exit = Assert.IsType<ActorSqliteAttemptExit>(owner.ReadExit(lease));
        Assert.Equal(ActorSqliteExitDisposition.Cancelled, exit.Disposition);
        Assert.NotNull(Property(exit, "Fault"));
        Assert.Null(owner.Claim(id));
        Assert.Equal(0L, file.Scalar("SELECT count(*) FROM actor_attempt_recoveries"));
    }

    [Fact]
    public void LostReplyReturnsTheWinningPersistedExitWithoutAReplay()
    {
        using var file = new ActorFile();
        var clock = new Clock();
        var contract = Contract<long>("Scalar", "scalar", false);
        var id = Submit<long>(file, clock, "uncertain", contract);
        var owner = file.Open(clock, after: () => throw new IOException("reply lost"));
        var lease = Assert.IsType<ActorSqliteClaim>(owner.Claim(id)).Lease;
        var failure = Assert.Throws<ActorSqliteOutcomeUncertainException>(() => Complete(owner, lease, contract, 111L));
        var reopened = file.Open(clock);
        Assert.False(Complete(reopened, lease, contract, 222L));
        var exit = Assert.IsType<ActorSqliteAttemptExit>(reopened.ReadExit(failure.Lease));
        Assert.Equal("111"u8.ToArray(), Bytes(Property(exit, "Completion")!, "Payload"));
    }

    [Fact]
    public void ProcessDeathBeforeCommitRollsBackExitAndAllowsOwnedCompletion() => CrashAtCommit(after: false);

    [Fact]
    public void ProcessDeathAfterCommitKeepsTheExitDespiteTheMissingReply() => CrashAtCommit(after: true);

    private static void CrashAtCommit(bool after)
    {
        var clock = new Clock();
        var contract = Contract<long>("Scalar", "scalar", false);
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } directory)
        {
            var path = Path.Combine(directory, "actors.db");
            var invocation = File.ReadAllText(Path.Combine(directory, "invocation"));
            void Pause()
            {
                File.WriteAllText(Path.Combine(directory, "paused"), "ready");
                using var never = new ManualResetEventSlim();
                Assert.False(never.Wait(TimeSpan.FromSeconds(40)));
            }
            var child = new ActorSqliteTargetedOwnership(path, App, Period, clock,
                beforeOutcomeCommit: after ? null : Pause, afterOutcomeCommit: after ? Pause : null);
            var current = Assert.IsType<ActorSqliteLease>(child.ObserveRunning(invocation));
            Complete(child, current, contract, 70L);
            throw new InvalidOperationException("The writer must stop before returning its outcome.");
        }

        using var file = new ActorFile();
        var store = file.Open(clock);
        var id = Submit<long>(file, clock, "crash", contract);
        var lease = Assert.IsType<ActorSqliteClaim>(store.Claim(id)).Lease;
        File.WriteAllText(Path.Combine(file.DirectoryPath, "invocation"), id);
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("vstest");
        start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        var test = after ? nameof(ProcessDeathAfterCommitKeepsTheExitDespiteTheMissingReply) : nameof(ProcessDeathBeforeCommitRollsBackExitAndAllowsOwnedCompletion);
        start.ArgumentList.Add($"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteTargetedOutcomeTests).FullName}.{test}");
        start.Environment[ChildDirectory] = file.DirectoryPath;
        using var writer = Process.Start(start)!;
        var stdout = writer.StandardOutput.ReadToEndAsync();
        var stderr = writer.StandardError.ReadToEndAsync();
        var marker = Path.Combine(file.DirectoryPath, "paused");
        try { SpinWait.SpinUntil(() => File.Exists(marker) || writer.HasExited, TimeSpan.FromSeconds(30)); }
        finally
        {
            if (!writer.HasExited) writer.Kill(entireProcessTree: true);
            writer.WaitForExit();
        }
        Assert.True(File.Exists(marker), stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
        var reopened = file.Open(clock);
        if (!after)
        {
            Assert.Null(reopened.ReadExit(lease));
            Assert.Equal(lease, reopened.ObserveRunning(id));
        }
        Assert.Equal(!after, Complete(reopened, lease, contract, 71L));
        var exit = Assert.IsType<ActorSqliteAttemptExit>(reopened.ReadExit(lease));
        Assert.Equal(after ? "70"u8.ToArray() : "71"u8.ToArray(), Bytes(Property(exit, "Completion")!, "Payload"));
        Assert.Null(reopened.Claim(id));
    }

    private static string Submit<T>(ActorFile file, Clock clock, string submission, object contract)
    {
        var unit = Contract<Unit>("Unit", "unit-input");
        var route = Construct(RuntimeType("TargetedIntakeRoute`2").MakeGenericType(typeof(Unit), typeof(T)),
            "Demo.Actor", "requested", "selected", unit, contract);
        var metadata = Assert.IsType<ReadOnlyMemory<byte>>(Property(route, "ContractMetadata"));
        var operation = Enum.Parse(RuntimeType("TargetedOperation"), "Dispatch");
        var request = Construct(RuntimeType("TargetedRequest"), App, submission, operation, "requested",
            "{}"u8.ToArray(), metadata.ToArray(), Array.Empty<byte>(), null, null);
        var intake = new ActorSqliteTargetedIntake(file.Path, App, TimeSpan.FromDays(1), clock);
        return Assert.IsType<Guid>(Call(typeof(ActorSqliteTargetedIntake).GetMethod("Accept")!, intake,
            [request, (Func<string?>)(() => "selected"), null])).ToString("D");
    }

    private static bool Complete<T>(ActorSqliteTargetedOwnership store, ActorSqliteLease lease, object contract, T value) =>
        Assert.IsType<bool>(Call(typeof(ActorSqliteTargetedOwnership).GetMethod("Complete", Instance)!.MakeGenericMethod(typeof(T)),
            store, [lease, contract, value]));

    private static bool Report(ActorSqliteTargetedOwnership store, ActorSqliteLease lease, Guid origin, TimeSpan? delay)
    {
        var attempt = Construct(RuntimeType("AttemptObservation`1").MakeGenericType(typeof(long)), false, 0L, null,
            new InvalidOperationException("private handler data"), new IOException("private cleanup data"));
        return Assert.IsType<bool>(Call(typeof(ActorSqliteTargetedOwnership).GetMethod("ReportFault", Instance)!.MakeGenericMethod(typeof(long)),
            store, [lease, attempt, origin, delay]));
    }

    private static object Contract<T>(string method, params object[] arguments) =>
        Call(RuntimeType("TargetedJsonContract`1").MakeGenericType(typeof(T)).GetMethod(method, Static)!, null, arguments)!;

    private static object Schema(string name, string kind)
    {
        var fieldType = RuntimeType("JsonRecordField");
        var fields = Array.CreateInstance(fieldType, 1);
        fields.SetValue(Construct(fieldType, name, Enum.Parse(RuntimeType("JsonRecordFieldKind"), kind), false, null, null), 0);
        return Construct(RuntimeType("JsonScalarRecordSchema"), fields);
    }

    private static object Record(object schema, object value) =>
        Call(RuntimeType("JsonScalarRecord").GetMethod("Create", Static)!, null, [schema, new[] { value }, new[] { true }])!;

    private static (bool, TRecord) ResultProjection<TRecord>(Answer answer) => (answer.Success, (TRecord)answer.Payload);

    private static Type RuntimeType(string name) => Core.GetType("DSharp.Runtime." + name, throwOnError: true)!;
    private static object Construct(Type type, params object?[] arguments) => Activator.CreateInstance(type, Instance, null, arguments, null)!;
    private static object? Property(object instance, string name) => instance.GetType().GetProperty(name, Instance)!.GetValue(instance);
    private static byte[] Bytes(object instance, string name) => Assert.IsType<byte[]>(Property(instance, name));

    private static object? Call(MethodInfo method, object? target, object?[] arguments)
    {
        try { return method.Invoke(target, arguments); }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private readonly record struct Unit;
    private sealed record Answer(bool Success, object Payload);

    private sealed class Clock : TimeProvider
    {
        private long ticks = Now.UtcTicks;
        internal void Set(long value) => Interlocked.Exchange(ref ticks, value);
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
    }

    private sealed class ActorFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-outcomes-");
        internal string DirectoryPath => directory.FullName;
        internal string Path => System.IO.Path.Combine(DirectoryPath, "actors.db");
        internal ActorFile() => ActorSqliteDatabase.OpenAndBind(Path, App).Dispose();
        internal ActorSqliteTargetedOwnership Open(Clock clock, Action? before = null, Action? after = null) =>
            new(Path, App, Period, clock, beforeOutcomeCommit: before, afterOutcomeCommit: after);

        internal object? Scalar(string sql) => Run(sql, command => command.ExecuteScalar());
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
