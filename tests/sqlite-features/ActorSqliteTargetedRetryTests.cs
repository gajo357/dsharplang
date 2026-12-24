using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Generated;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;
using Worker = DSharp.Runtime.Sqlite.ActorSqliteTargetedExecutor<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Record_0, DSharp.Generated.__DSharp_Union_3<DSharp.Generated.__DSharp_Record_1, DSharp.Generated.__DSharp_Record_2>>;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteTargetedRetryTests
{
    private const string App = "durable-generated";
    private const string Selected = "worker-default-v1";
    private const string RestartFile = "DSHARP_RETRY_RESTART_FILE";
    private const string RestartInvocation = "DSHARP_RETRY_RESTART_INVOCATION";
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(7);
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 0, 0, 0, TimeSpan.Zero);
    private static readonly ActorSqliteRetryPolicy Retry = new(3, Delay, true);

    [Fact]
    public async Task SharesTheAcceptedBudgetAcrossGeneratedFaultAndProcessExpiry()
    {
        if (Environment.GetEnvironmentVariable(RestartFile) is { } restartFile)
        {
            await ClaimInReplacementProcess(restartFile, Environment.GetEnvironmentVariable(RestartInvocation)!);
            return;
        }

        using var file = new StoreFile();
        var clock = new Clock();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var intake = Intake(file.Path, clock, Retry);
        var ownership = intake.OpenOwnership(Lease);
        string id;
        ActorSqliteLease first;
        await using (var host = await OpenHost(intake, async number =>
        {
            if (number != 7) return number;
            entered.SetResult();
            await finish.Task.WaitAsync(TimeSpan.FromSeconds(15));
            throw Transient();
        }))
        {
            id = await Submit(host, "primary", 7);
            var independent = await Submit(host, "independent", 9);
            var pending = Executor(host).TryRunAsync(id);
            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(15));
                first = Assert.IsType<ActorSqliteLease>(ownership.ObserveRunning(id));
            }
            finally { finish.TrySetResult(); }
            var firstExit = Assert.IsType<ActorSqliteAttemptExit>((await pending).Exit);
            Assert.Equal(ActorSqliteExitDisposition.Rescheduled, firstExit.Disposition);
            Assert.Equal((Start + Delay).UtcTicks, firstExit.EligibleAtUtcTicks);
            AssertIdentity(firstExit, id);
            AssertFault(firstExit, "transient_handle");
            Assert.Null(ownership.ObserveRunning(id));
            Assert.Null(ownership.Renew(first));
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await Executor(host).TryRunAsync(id)).Status);
            Assert.Equal(ActorSqliteExitDisposition.Completed, (await Executor(host).TryRunAsync(independent)).Exit!.Disposition);
        }

        await Restart(file.Path, id);
        var second = Assert.IsType<ActorSqliteLease>(ownership.ObserveRunning(id));
        Assert.NotEqual(first.AttemptId, second.AttemptId);
        Assert.NotEqual(first.Token, second.Token);
        clock.Set(second.UntilUtcTicks);
        await using var reopened = await OpenHost(Intake(file.Path, clock), _ => Task.FromException<int>(Transient()));
        var expiry = Assert.IsType<ActorSqliteAttemptExit>((await Executor(reopened).TryRunAsync(id)).Exit);
        Assert.Equal(ActorSqliteExitDisposition.Rescheduled, expiry.Disposition);
        Assert.Equal(second.UntilUtcTicks + Delay.Ticks, expiry.EligibleAtUtcTicks);
        AssertIdentity(expiry, id);
        AssertFault(expiry, "lease_expired");
        Assert.Equal(expiry.EligibleAtUtcTicks, ownership.ReadExit(second)!.EligibleAtUtcTicks);
        Assert.Null(ownership.ReadExit(second with { Token = first.Token }));
        Assert.Null(ownership.ObserveRunning(id));
        Assert.False(ownership.RecoverExpired(second, TimeSpan.Zero));
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await Executor(reopened).TryRunAsync(id)).Status);

        clock.Set(expiry.EligibleAtUtcTicks!.Value);
        var terminal = Assert.IsType<ActorSqliteAttemptExit>((await Executor(reopened).TryRunAsync(id)).Exit);
        Assert.Equal(ActorSqliteExitDisposition.Failed, terminal.Disposition);
        Assert.Null(terminal.EligibleAtUtcTicks);
        AssertIdentity(terminal, id);
        AssertFault(terminal, "transient_handle");
        Assert.Equal(3L, file.AttemptCount(id));
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await Executor(reopened).TryRunAsync(id)).Status);
        Assert.Equal((Start + Delay).UtcTicks, ownership.ReadExit(first)!.EligibleAtUtcTicks);
    }

    private static async Task ClaimInReplacementProcess(string path, string id)
    {
        var clock = new Clock();
        clock.Set((Start + Delay).UtcTicks - 1);
        var replacementPolicy = new ActorSqliteRetryPolicy(1, TimeSpan.FromSeconds(1), false);
        var intake = Intake(path, clock, replacementPolicy);
        await using var replacement = await OpenHost(intake, _ => throw new InvalidOperationException("The replacement must not run."),
            implementation: "replacement");
        Assert.Equal(id, await Submit(replacement, "primary", 7));
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await Executor(replacement).TryRunAsync(id)).Status);
        clock.Set((Start + Delay).UtcTicks);
        var claim = Assert.IsType<ActorSqliteClaim>(intake.OpenOwnership(Lease).Claim(id));
        Assert.Equal(Selected, claim.Work.SelectedActorId);
        Assert.Equal("worker", claim.Work.RequestedActorId);
        Assert.Equal(id, claim.Work.InvocationId);
        Assert.Equal((Start + Delay + Lease).UtcTicks, claim.Lease.UntilUtcTicks);
        // The process returns without finalizing the second, committed claim.
    }

    [Fact]
    public async Task KeepsBusinessResultsAndNonRetryableFaultsTerminal()
    {
        using var file = new StoreFile();
        var clock = new Clock();
        string legacy;
        await using (var earlierHost = await OpenHost(Intake(file.Path, clock), Task.FromResult))
            legacy = await Submit(earlierHost, "legacy", 7);

        using var cancelled = new CancellationTokenSource();
        var intake = Intake(file.Path, clock, Retry);
        await using (var host = await OpenHost(intake, value => value switch
        {
            7 or 8 => Task.FromException<int>(Transient()),
            9 => Task.FromException<int>(new InvalidOperationException("unclassified private failure")),
            10 => CancelAndFail(),
            _ => Task.FromResult(value)
        }, failReleaseFor: 8))
        {
            var legacyExit = (await Executor(host).TryRunAsync(legacy)).Exit!;
            Assert.Equal(ActorSqliteExitDisposition.Failed, legacyExit.Disposition);
            Assert.Equal(1L, file.AttemptCount(legacy));
            var business = await Submit(host, "business", -5);
            var answer = (await Executor(host).TryRunAsync(business)).Exit!;
            Assert.Equal(ActorSqliteExitDisposition.Completed, answer.Disposition);
            Assert.Null(Get(answer, "Fault"));
            Assert.Equal("{\"case\":\"Error\",\"value\":{\"reason\":\"declined\"}}"u8.ToArray(),
                Assert.IsType<byte[]>(Get(Get(answer, "Completion")!, "Payload")));
            var cleanup = await Submit(host, "cleanup", 8);
            var cleanupExit = (await Executor(host).TryRunAsync(cleanup)).Exit!;
            Assert.Equal(ActorSqliteExitDisposition.Failed, cleanupExit.Disposition);
            AssertFault(cleanupExit, "transient_handle");
            Assert.Single(Assert.IsAssignableFrom<System.Collections.IEnumerable>(Get(Get(cleanupExit, "Fault")!, "Cleanup")));
            var unknown = await Submit(host, "unknown", 9);
            var unknownExit = (await Executor(host).TryRunAsync(unknown)).Exit!;
            Assert.Equal(ActorSqliteExitDisposition.Failed, unknownExit.Disposition);
            AssertFault(unknownExit, "handle");
            var interrupted = await Submit(host, "interrupted", 10);
            Assert.Equal(ActorSqliteExitDisposition.Failed, (await Executor(host).TryRunAsync(interrupted, cancelled.Token)).Exit!.Disposition);
            foreach (var invocation in new[] { business, cleanup, unknown, interrupted })
                Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await Executor(host).TryRunAsync(invocation)).Status);
        }

        await using var optedOut = await OpenHost(Intake(file.Path, clock, Retry with { RetryEffects = false }),
            _ => Task.FromException<int>(Transient()));
        var blockedRetry = await Submit(optedOut, "no-effect-retry", 7);
        var optedOutExit = (await Executor(optedOut).TryRunAsync(blockedRetry)).Exit!;
        Assert.Equal(ActorSqliteExitDisposition.Failed, optedOutExit.Disposition);
        AssertFault(optedOutExit, "transient_handle");

        Task<int> CancelAndFail()
        {
            cancelled.Cancel();
            return Task.FromException<int>(Transient());
        }
    }

    [Fact]
    public async Task RetainsExhaustedExpiryAndKeepsIncompatibleRecipesBlocked()
    {
        using var file = new StoreFile();
        var clock = new Clock();
        var initial = Intake(file.Path, clock, Retry with { MaxAttempts = 1 });
        string expires;
        string incompatible;
        await using (var original = await OpenHost(initial, Task.FromResult))
        {
            expires = await Submit(original, "expires", 1);
            incompatible = await Submit(original, "incompatible", 2);
        }

        var ownership = initial.OpenOwnership(Lease);
        var lease = ownership.Claim(expires)!.Lease;
        clock.Set(lease.UntilUtcTicks);
        await using var changed = await OpenHost(Intake(file.Path, clock, Retry), _ => throw new InvalidOperationException(),
            implementation: "replacement");
        var expiry = Assert.IsType<ActorSqliteAttemptExit>((await Executor(changed).TryRunAsync(expires)).Exit);
        Assert.Equal(ActorSqliteExitDisposition.Failed, expiry.Disposition);
        Assert.Null(expiry.EligibleAtUtcTicks);
        AssertFault(expiry, "lease_expired");
        Assert.Equal(1L, file.AttemptCount(expires));
        var missing = await Executor(changed).TryRunAsync(incompatible);
        Assert.Equal(ActorSqliteExecutionStatus.Blocked, missing.Status);
        Assert.Equal(Selected, missing.Block!.Work.SelectedActorId);
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await Executor(changed).TryRunAsync(incompatible)).Status);
    }

    [Fact]
    public void RejectsInvalidOrUnsupportedPolicyBeforeUpgradingTheStore()
    {
        using var file = new StoreFile();
        var clock = new Clock();
        foreach (var invalid in new[] { Retry with { MaxAttempts = 0 }, Retry with { Delay = TimeSpan.Zero },
            Retry with { Delay = TimeSpan.MaxValue }, Retry with { DelayKind = (ActorSqliteRetryDelayKind)1 } })
            Assert.Throws<ArgumentOutOfRangeException>(() => Intake(file.Path, clock, invalid).ValidateReady(App));
        Assert.Equal(4L, file.Version());
    }

    private static async Task Restart(string path, string invocation)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("vstest");
        start.ArgumentList.Add(typeof(ActorSqliteTargetedRetryTests).Assembly.Location);
        start.ArgumentList.Add($"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteTargetedRetryTests).FullName}.{nameof(SharesTheAcceptedBudgetAcrossGeneratedFaultAndProcessExpiry)}");
        start.Environment[RestartFile] = path;
        start.Environment[RestartInvocation] = invocation;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException("The replacement SQLite process did not finish.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, output);
    }

    private static void AssertIdentity(ActorSqliteAttemptExit exit, string id)
    {
        Assert.Equal(id, exit.Work.InvocationId);
        Assert.Equal("primary", exit.Work.SubmissionId);
        Assert.Equal("worker", exit.Work.RequestedActorId);
        Assert.Equal(Selected, exit.Work.SelectedActorId);
        Assert.Equal("dispatch", exit.Work.Operation);
        Assert.Null(exit.Work.TargetKey);
    }

    private static void AssertFault(ActorSqliteAttemptExit exit, string classification)
    {
        var primary = Get(Get(exit, "Fault")!, "Primary")!;
        Assert.Equal(classification, Get(primary, "Classification"));
        Assert.Empty(Assert.IsType<byte[]>(Get(primary, "Diagnostic")));
    }

    // Reuse the existing checked recipe, scoped adapter and core visibility boundary.
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly Type Fixture = typeof(ActorSqliteTargetedExecutionTests);
    private static object? Get(object instance, string member) => instance.GetType().GetProperty(member, Instance)!.GetValue(instance);
    private static Worker Executor(IAsyncDisposable host) => Assert.IsType<Worker>(Get(host, "Worker"));
    private static Exception Transient() => (Exception)Activator.CreateInstance(typeof(IActorDispatcher).Assembly
        .GetType("DSharp.Runtime.TransientActorExecutionException", throwOnError: true)!, nonPublic: true)!;

    private static async Task<IAsyncDisposable> OpenHost(ActorSqliteTargetedIntake intake, Func<int, Task<int>> read,
        string implementation = Selected, int? failReleaseFor = null)
    {
        var provider = Fixture.GetNestedType("Provider", BindingFlags.NonPublic)!;
        var instance = Activator.CreateInstance(provider, nonPublic: true)!;
        provider.GetProperty("Read", Instance)!.SetValue(instance, read);
        provider.GetProperty("FailReleaseFor", Instance)!.SetValue(instance, failReleaseFor);
        var start = (Task)CallFixture("Ready", intake, instance, implementation, "number");
        await start;
        return Assert.IsAssignableFrom<IAsyncDisposable>(Get(start, "Result"));
    }

    private static Task<string> Submit(IAsyncDisposable host, string submission, int value) =>
        (Task<string>)CallFixture("Submit", host, submission, value);

    private static object CallFixture(string name, params object[] arguments)
    {
        try { return Fixture.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, arguments)!; }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private static ActorSqliteTargetedIntake Intake(string path, Clock clock, ActorSqliteRetryPolicy? policy = null) =>
        new(path, App, TimeSpan.FromDays(1), clock, retryPolicies: policy is null ? null :
            new Dictionary<string, ActorSqliteRetryPolicy> { ["worker"] = policy });

    private sealed class Clock : TimeProvider
    {
        private long ticks = Start.UtcTicks;
        internal void Set(long value) => Interlocked.Exchange(ref ticks, value);
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
    }

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("ds-retry-");
        internal string Path => System.IO.Path.Combine(directory.FullName, "actors.db");
        internal StoreFile() => ActorSqliteDatabase.OpenAndBind(Path, App).Dispose();

        internal long AttemptCount(string invocation) => Scalar(
            "SELECT COUNT(*) FROM actor_attempts WHERE invocation_id = $invocation", invocation);
        internal long Version() => Scalar("PRAGMA user_version", "");

        private long Scalar(string sql, string invocation)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.AddWithValue("$invocation", invocation);
            return Assert.IsType<long>(command.ExecuteScalar());
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
