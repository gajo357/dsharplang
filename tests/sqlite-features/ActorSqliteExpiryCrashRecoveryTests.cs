using System.Diagnostics;
using System.Reflection;
using DSharp.Runtime.Sqlite;
using Xunit;
using Worker = DSharp.Runtime.Sqlite.ActorSqliteTargetedExecutor<DSharp.Generated.__DSharp_Interface_0,
    DSharp.Generated.__DSharp_Record_0,
    DSharp.Generated.__DSharp_Union_3<DSharp.Generated.__DSharp_Record_1, DSharp.Generated.__DSharp_Record_2>>;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteExpiryCrashRecoveryTests
{
    private const string App = "durable-generated";
    private const string Target = "worker";
    private const string Selected = "worker-default-v1";
    private const string ChildDirectory = "DSHARP_SQLITE_EXPIRY_CRASH_DIRECTORY";
    private const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(7);
    private static readonly Type Fixture = typeof(ActorSqliteTargetedRetryTests);

    [Fact]
    public Task ProcessDeathBeforeExpiryCommitLeavesRecoveryAvailable() => VerifyRecovery(afterCommit: false);

    [Fact]
    public Task ProcessDeathAfterExpiryCommitPreservesRetryEligibility() => VerifyRecovery(afterCommit: true);

    private static async Task VerifyRecovery(bool afterCommit)
    {
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } childDirectory)
        {
            PauseAtExpiryCommit(childDirectory, afterCommit);
            return;
        }

        var directory = Directory.CreateTempSubdirectory("dsharp-expiry-crash-");
        try
        {
            var path = DatabasePath(directory.FullName);
            using (ActorSqliteDatabase.OpenAndBind(path, App)) { }
            var clock = new Clock();
            var intake = Intake(path, clock, new(2, Delay, RetryEffects: true));
            var ownership = intake.OpenOwnership(Lease);
            ActorSqliteLease expired;
            await using (var original = await OpenHost(intake, _ => throw new InvalidOperationException("The first claim must be left running.")))
            {
                var id = await (Task<string>)InvokeFixture("Submit", original, "expiry-crash", 42);
                expired = Assert.IsType<ActorSqliteClaim>(ownership.Claim(id)).Lease;
            }

            await TerminateAtCommit(directory.FullName, expired.InvocationId, afterCommit);

            var replacement = Intake(path, clock, new(1, TimeSpan.FromSeconds(1), RetryEffects: false));
            ownership = replacement.OpenOwnership(Lease);
            var invocation = expired.InvocationId;
            var reads = 0;
            ActorSqliteLease? active = null;
            await using var reopened = await OpenHost(replacement, value =>
            {
                reads++;
                active = ownership.ObserveRunning(invocation);
                return Task.FromResult(value);
            });
            var worker = Assert.IsType<Worker>(Property(reopened, "Worker"));
            var recoveryTick = expired.UntilUtcTicks + 1;
            clock.Ticks = recoveryTick;

            ActorSqliteAttemptExit exit;
            if (afterCommit)
            {
                exit = Assert.IsType<ActorSqliteAttemptExit>(ownership.ReadExit(expired));
                Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await worker.TryRunAsync(invocation)).Status);
            }
            else
            {
                Assert.Null(ownership.ReadExit(expired));
                Assert.Equal(expired, ownership.ObserveRunning(invocation));
                var recovered = await worker.TryRunAsync(invocation);
                Assert.Equal(ActorSqliteExecutionStatus.Exited, recovered.Status);
                exit = Assert.IsType<ActorSqliteAttemptExit>(recovered.Exit);
            }

            var eligibleAt = (afterCommit ? expired.UntilUtcTicks : recoveryTick) + Delay.Ticks;
            AssertRetry(exit, invocation, eligibleAt);
            Assert.Equal(0, reads);
            Assert.Null(ownership.ObserveRunning(invocation));
            Assert.Null(ownership.Renew(expired));
            Assert.False(ownership.RecoverExpired(expired));
            Assert.Null(ownership.ReadExit(expired with { Token = "another-owner" }));

            clock.Ticks = eligibleAt - 1;
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await worker.TryRunAsync(invocation)).Status);
            Assert.Equal(0, reads);
            clock.Ticks = eligibleAt;
            var finished = await worker.TryRunAsync(invocation);
            Assert.Equal(ActorSqliteExecutionStatus.Exited, finished.Status);
            var completion = Assert.IsType<ActorSqliteAttemptExit>(finished.Exit);
            Assert.Equal(ActorSqliteExitDisposition.Completed, completion.Disposition);
            Assert.Equal(invocation, completion.Work.InvocationId);
            Assert.Equal(Selected, completion.Work.SelectedActorId);
            Assert.Equal("{\"case\":\"Success\",\"value\":{\"code\":42}}"u8.ToArray(),
                Assert.IsType<byte[]>(Property(Property(completion, "Completion")!, "Payload")));
            var retry = Assert.IsType<ActorSqliteLease>(active);
            Assert.NotEqual(expired.AttemptId, retry.AttemptId);
            Assert.NotEqual(expired.Token, retry.Token);
            Assert.Equal(1, reads);
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await worker.TryRunAsync(invocation)).Status);
            AssertRetry(Assert.IsType<ActorSqliteAttemptExit>(ownership.ReadExit(expired)), invocation, eligibleAt);
        }
        finally { directory.Delete(recursive: true); }
    }

    private static void PauseAtExpiryCommit(string directory, bool afterCommit)
    {
        var invocation = File.ReadAllText(Path.Combine(directory, "invocation"));
        var clock = new Clock();
        var ownership = new ActorSqliteTargetedOwnership(DatabasePath(directory), App, Lease, clock,
            beforeOutcomeCommit: afterCommit ? null : Pause, afterOutcomeCommit: afterCommit ? Pause : null);
        clock.Ticks = Assert.IsType<ActorSqliteLease>(ownership.ObserveRunning(invocation)).UntilUtcTicks;
        ownership.RecoverExecutionExpiry(invocation);
        throw new InvalidOperationException("The recovery process must stop at its selected commit hook.");

        void Pause()
        {
            File.WriteAllText(Path.Combine(directory, "paused"), "ready");
            using var never = new ManualResetEventSlim();
            never.Wait(TimeSpan.FromSeconds(45));
        }
    }

    private static async Task TerminateAtCommit(string directory, string invocation, bool afterCommit)
    {
        File.WriteAllText(Path.Combine(directory, "invocation"), invocation);
        var name = afterCommit ? nameof(ProcessDeathAfterExpiryCommitPreservesRetryEligibility)
            : nameof(ProcessDeathBeforeExpiryCommitLeavesRecoveryAvailable);
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("vstest");
        start.ArgumentList.Add(typeof(ActorSqliteExpiryCrashRecoveryTests).Assembly.Location);
        start.ArgumentList.Add($"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteExpiryCrashRecoveryTests).FullName}.{name}");
        start.Environment[ChildDirectory] = directory;
        using var writer = Process.Start(start)!;
        var output = writer.StandardOutput.ReadToEndAsync();
        var errors = writer.StandardError.ReadToEndAsync();
        var marker = Path.Combine(directory, "paused");
        var elapsed = Stopwatch.StartNew();
        try
        {
            while (!File.Exists(marker) && !writer.HasExited && elapsed.Elapsed < TimeSpan.FromSeconds(30))
                await Task.Delay(25);
            Assert.False(writer.HasExited && File.Exists(marker), "The process exited before it could be terminated at the commit hook.");
        }
        finally
        {
            try { if (!writer.HasExited) writer.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) when (writer.HasExited) { }
            await writer.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        }
        Assert.True(File.Exists(marker), await output + await errors);
    }

    private static void AssertRetry(ActorSqliteAttemptExit exit, string invocation, long eligibleAt)
    {
        Assert.Equal(ActorSqliteExitDisposition.Rescheduled, exit.Disposition);
        Assert.Equal(eligibleAt, exit.EligibleAtUtcTicks);
        Assert.Equal(invocation, exit.Work.InvocationId);
        Assert.Equal(Target, exit.Work.RequestedActorId);
        Assert.Equal(Selected, exit.Work.SelectedActorId);
        Assert.Null(Property(exit, "Completion"));
        var primary = Property(Property(exit, "Fault")!, "Primary")!;
        Assert.Equal("lease_expired", Property(primary, "Classification"));
        Assert.Empty(Assert.IsType<byte[]>(Property(primary, "Diagnostic")));
    }

    private static ActorSqliteTargetedIntake Intake(string path, Clock clock, ActorSqliteRetryPolicy policy) =>
        new(path, App, TimeSpan.FromDays(1), clock,
            retryPolicies: new Dictionary<string, ActorSqliteRetryPolicy> { [Target] = policy });

    private static Task<IAsyncDisposable> OpenHost(ActorSqliteTargetedIntake intake, Func<int, Task<int>> read) =>
        (Task<IAsyncDisposable>)InvokeFixture("OpenHost", intake, read, Selected, null);

    private static object InvokeFixture(string name, params object?[] arguments) => Fixture
        .GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, arguments)!;

    private static object? Property(object instance, string name) => instance.GetType().GetProperty(name, Instance)!.GetValue(instance);

    private static string DatabasePath(string directory) => Path.Combine(directory, "actors.db");

    private sealed class Clock : TimeProvider
    {
        internal long Ticks { get; set; } = new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero).UtcTicks;
        public override DateTimeOffset GetUtcNow() => new(Ticks, TimeSpan.Zero);
    }
}
