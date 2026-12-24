using System.Diagnostics;
using DSharp.Generated;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;
using Answer = DSharp.Generated.__DSharp_Union_3<DSharp.Generated.__DSharp_Record_1, DSharp.Generated.__DSharp_Record_2>;
using Reader = DSharp.Generated.__DSharp_Interface_0;
using Request = DSharp.Generated.__DSharp_Record_0;
using Host = DSharp.Runtime.CheckedApplicationHost<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Record_0, DSharp.Generated.__DSharp_Union_3<DSharp.Generated.__DSharp_Record_1, DSharp.Generated.__DSharp_Record_2>>;
using Route = DSharp.Runtime.TargetedIntakeRoute<DSharp.Generated.__DSharp_Record_0, DSharp.Generated.__DSharp_Union_3<DSharp.Generated.__DSharp_Record_1, DSharp.Generated.__DSharp_Record_2>>;
using Router = DSharp.Runtime.CheckedTargetedDispatcher<DSharp.Generated.__DSharp_Record_0, DSharp.Generated.__DSharp_Union_3<DSharp.Generated.__DSharp_Record_1, DSharp.Generated.__DSharp_Record_2>>;
using Executor = DSharp.Runtime.Sqlite.ActorSqliteTargetedExecutor<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Record_0, DSharp.Generated.__DSharp_Union_3<DSharp.Generated.__DSharp_Record_1, DSharp.Generated.__DSharp_Record_2>>;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteTargetedExecutionTests
{
    private const string App = "durable-generated";
    private const string Selected = "worker-default-v1";
    private const string ChildPath = "DSHARP_EXECUTION_RESTART_FILE";
    private const string ChildInvocation = "DSHARP_EXECUTION_RESTART_INVOCATION";
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GeneratedWorkAndItsBusinessAnswerSurviveAProcessRestart()
    {
        if (Environment.GetEnvironmentVariable(ChildPath) is { } childPath)
        {
            var childHost = await Ready(Open(childPath, new Clock()), new Provider());
            await using (childHost)
            {
                var id = Environment.GetEnvironmentVariable(ChildInvocation)!;
                var result = await childHost.Worker.TryRunAsync(id);
                Assert.Equal(ActorSqliteExecutionStatus.Exited, result.Status);
                Assert.Equal(ActorSqliteExitDisposition.Completed, result.Exit!.Disposition);
                Assert.Equal(1, childHost.Provider.Reads);
                Assert.Equal(1, childHost.Provider.AttemptReleases);
            }
            return;
        }

        using var file = new StoreFile();
        var application = await Ready(Open(file.Path, new Clock()), new Provider());
        string invocation;
        await using (application)
        {
            invocation = await Submit(application, "restart", -5);
            Assert.Equal(0, application.Provider.Reads);
            Assert.Equal("eligible", file.Value(invocation, "state"));
        }
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("vstest");
        start.ArgumentList.Add(typeof(ActorSqliteTargetedExecutionTests).Assembly.Location);
        start.ArgumentList.Add($"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteTargetedExecutionTests).FullName}.{nameof(GeneratedWorkAndItsBusinessAnswerSurviveAProcessRestart)}");
        start.Environment[ChildPath] = file.Path;
        start.Environment[ChildInvocation] = invocation;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException("The restarted SQLite actor did not complete.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, output);
        Assert.Equal("completed", file.Value(invocation, "state"));
        var lease = new ActorSqliteLease(invocation, (string)file.Value(invocation, "attempt_id")!,
            (string)file.Value(invocation, "token_id")!, (long)file.Value(invocation, "lease_until_utc_ticks")!);
        var exit = Assert.IsType<ActorSqliteAttemptExit>(Open(file.Path, new Clock()).OpenOwnership(Lease).ReadExit(lease));
        Assert.Equal(Selected, exit.Work.SelectedActorId);
        Assert.Equal("worker", exit.Work.RequestedActorId);
        Assert.Equal("{\"case\":\"Error\",\"value\":{\"reason\":\"declined\"}}"u8.ToArray(), exit.Completion!.Payload);
        Assert.Equal(application.Route.Result.Metadata.Bytes, exit.Completion.ContractMetadata);
    }

    [Fact]
    public async Task ReplacedRegistryBlocksMissingAndIncompatibleRecipesWithoutFallback()
    {
        using var file = new StoreFile();
        var clock = new Clock();
        var initial = await Ready(Open(file.Path, clock), new Provider());
        string missing;
        string incompatible;
        await using (initial)
        {
            missing = await Submit(initial, "missing", 11);
            incompatible = await Submit(initial, "incompatible", 12);
            Assert.Equal(0, initial.Provider.Acquisitions);
        }
        await using (var different = await Ready(Open(file.Path, clock), new Provider(), "new-default"))
        {
            var result = await different.Worker.TryRunAsync(missing);
            Assert.Equal(ActorSqliteExecutionStatus.Blocked, result.Status);
            Assert.Equal(BlockReason.ImplementationUnavailable, result.Block!.Reason);
            Assert.False(await different.Worker.TryReleaseBlockAsync(missing, result.Block.Id));
            Assert.Equal(0, different.Provider.Reads);
        }
        await using (var changed = await Ready(Open(file.Path, clock), new Provider(), inputField: "changed"))
        {
            var result = await changed.Worker.TryRunAsync(incompatible);
            Assert.Equal(ActorSqliteExecutionStatus.Blocked, result.Status);
            Assert.Equal(BlockReason.Incompatible, result.Block!.Reason);
            Assert.False(await changed.Worker.TryReleaseBlockAsync(incompatible, result.Block.Id));
            Assert.Equal(0, changed.Provider.Acquisitions);
        }
        await using var compatible = await Ready(Open(file.Path, clock), new Provider { Read = value => Task.FromResult(value + 10) });
        foreach (var invocation in new[] { missing, incompatible })
        {
            var block = Assert.IsType<ActorSqliteExecutionBlock>(compatible.Worker.ReadBlock(invocation));
            Assert.Equal(Selected, block.Work.SelectedActorId);
            Assert.Equal("blocked", file.Value(invocation, "state"));
            Assert.False(await compatible.Worker.TryReleaseBlockAsync(invocation, "stale-block-id"));
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await compatible.Worker.TryRunAsync(invocation)).Status);
            Assert.True(await compatible.Worker.TryReleaseBlockAsync(invocation, block.Id));
            Assert.False(await compatible.Worker.TryReleaseBlockAsync(invocation, block.Id));
            Assert.Equal(Selected, (await compatible.Worker.TryRunAsync(invocation)).Exit!.Work.SelectedActorId);
            Assert.Null(compatible.Worker.ReadBlock(invocation));
        }
        Assert.Equal(2, compatible.Provider.Reads);
        Assert.Equal(2, compatible.Provider.AttemptReleases);
    }

    [Fact]
    public async Task KeepsMalformedAndFaultedWorkSeparateFromHealthyWorkAndReleasesEveryAcquisition()
    {
        using var file = new StoreFile();
        var faultEntered = Signal();
        var releaseFault = Signal();
        var provider = new Provider
        {
            Read = async value =>
            {
                if (value != 2) return value;
                faultEntered.TrySetResult();
                await releaseFault.Task.WaitAsync(Wait);
                throw new InvalidOperationException("private handler text");
            },
            FailReleaseFor = 2
        };
        var intake = Open(file.Path, new Clock());
        await using var app = await Ready(intake, provider);
        var malformedId = await Submit(app, "malformed", 1);
        var faultId = await Submit(app, "fault", 2);
        var healthyId = await Submit(app, "healthy", 7);
        file.DamagePayload(malformedId);
        var wrongStore = new Executor(app.Host, Open(file.Path, new Clock()), Lease);
        Assert.Equal(ActorSqliteExecutionStatus.HostUnavailable, (await wrongStore.TryRunAsync(healthyId)).Status);
        Assert.Equal("eligible", file.Value(healthyId, "state"));

        var malformed = (await app.Worker.TryRunAsync(malformedId)).Exit!;
        Assert.Equal(ActorSqliteExitDisposition.Failed, malformed.Disposition);
        FaultStage(malformed.Fault!.Primary!, "setup");
        Assert.Equal(0, provider.Acquisitions);

        var fault = app.Worker.TryRunAsync(faultId);
        try
        {
            await faultEntered.Task.WaitAsync(Wait);
            var healthy = (await app.Worker.TryRunAsync(healthyId).WaitAsync(Wait)).Exit!;
            Assert.Equal("{\"case\":\"Success\",\"value\":{\"code\":7}}"u8.ToArray(), healthy.Completion!.Payload);
            Assert.Equal(ActorSqliteExitDisposition.Completed, healthy.Disposition);
            Assert.Equal(1, provider.AttemptReleases);
        }
        finally { releaseFault.TrySetResult(); }
        var failed = (await fault.WaitAsync(Wait)).Exit!;
        Assert.Equal(ActorSqliteExitDisposition.Failed, failed.Disposition);
        Assert.Null(failed.Completion);
        FaultStage(failed.Fault!.Primary!, "handle");
        FaultStage(Assert.Single(failed.Fault.Cleanup), "cleanup");
        Assert.Equal(2, provider.Acquisitions);
        Assert.Equal(2, provider.Reads);
        Assert.Equal(2, provider.AttemptReleases);
    }

    [Fact]
    public async Task StaleGeneratedHandleCleansUpAndCannotOverwriteItsReplacement()
    {
        using var file = new StoreFile();
        var clock = new Clock();
        var entered = Signal();
        var release = Signal();
        var reads = 0;
        var provider = new Provider
        {
            Read = async value =>
            {
                if (Interlocked.Increment(ref reads) != 1) return value + 1;
                entered.TrySetResult();
                await release.Task.WaitAsync(Wait);
                return value;
            }
        };
        var intake = Open(file.Path, clock);
        await using var app = await Ready(intake, provider);
        var id = await Submit(app, "takeover", 21);
        var old = app.Worker.TryRunAsync(id);
        Task<HostShutdownResult>? stopping = null;
        try
        {
            await entered.Task.WaitAsync(Wait);
            var owner = intake.OpenOwnership(Lease);
            var observed = Assert.IsType<ActorSqliteLease>(owner.ObserveRunning(id));
            clock.Set(observed.UntilUtcTicks);
            Assert.True(owner.RecoverExpired(observed, TimeSpan.Zero));
            var replacement = await app.Worker.TryRunAsync(id).WaitAsync(Wait);
            Assert.Equal("{\"case\":\"Success\",\"value\":{\"code\":22}}"u8.ToArray(), replacement.Exit!.Completion!.Payload);
            Assert.Null(owner.ReadExit(observed));
            stopping = app.Host.StopAsync();
            Assert.False(stopping.IsCompleted);
            Assert.Equal(0, provider.HostReleases);
            Assert.Equal(ActorSqliteExecutionStatus.HostUnavailable, (await app.Worker.TryRunAsync(id)).Status);
        }
        finally { release.TrySetResult(); }
        Assert.Equal(ActorSqliteExecutionStatus.OwnershipLost, (await old.WaitAsync(Wait)).Status);
        await stopping!.WaitAsync(Wait);
        Assert.Equal(2, provider.Reads);
        Assert.Equal(2, provider.AttemptReleases);
        Assert.Equal(1, provider.HostReleases);
        Assert.Equal("completed", file.Value(id, "state"));
    }

    [Fact]
    public async Task AwaitedAdmissionUsesTheSamePinnedExecutor()
    {
        using var file = new StoreFile();
        var intake = Open(file.Path, new Clock());
        await using var app = await Ready(intake, new Provider());
        var parentId = await Submit(app, "parent", 1);
        var parent = Assert.IsType<ActorSqliteClaim>(intake.OpenOwnership(Lease).Claim(parentId));
        var lease = parent.Lease;
        var admitted = app.Router.AcceptAwaited("child", app.Route, new Request(15), new(parentId, lease.AttemptId, lease.Token));
        var executed = await app.Worker.TryRunAsync(admitted.InvocationId!.Value.ToString("D"));
        var exit = Assert.IsType<ActorSqliteAttemptExit>(executed.Exit);
        Assert.Equal(ActorSqliteExitDisposition.Completed, exit.Disposition);
        Assert.Equal("invoke", exit.Work.Operation);
        Assert.Equal(parentId, exit.Work.ParentInvocationId);
        Assert.Equal(lease.AttemptId, exit.Work.ParentAttemptId);
        Assert.Equal("{\"case\":\"Success\",\"value\":{\"code\":15}}"u8.ToArray(), exit.Completion!.Payload);
    }

    [Fact]
    public async Task CommitsScalarAndUnitAnswersThroughTheOwnedExecutionPath()
    {
        using var file = new StoreFile();
        var clock = new Clock();
        var unit = TargetedJsonContract<__DSharp_Unit>.Unit("unit");
        await Check("scalar", TargetedJsonContract<int>.Scalar("int"), 42, "42"u8.ToArray());
        await Check("empty", unit, default, "{}"u8.ToArray());

        async Task Check<T>(string key, TargetedJsonContract<T> output, T answer, byte[] payload)
        {
            var host = new CheckedApplicationHost<Reader, __DSharp_Unit, T>();
            var intake = Open(file.Path, clock);
            var route = new TargetedIntakeRoute<__DSharp_Unit, T>(key, key, key, unit, output);
            var router = new CheckedTargetedDispatcher<__DSharp_Unit, T>(App, route, intake);
            var resource = new Provider();
            var settings = new ConfigurationRegistration(new([]), [new("default", null)], [], defaults: "{}"u8.ToArray());
            try
            {
                Assert.Null(await host.StartAsync(resource, supplied => new(key, "Reader", supplied, false,
                    static (_, _) => new object(), (_, _) => Task.FromResult(answer)), settings,
                    "default", [], (current, _, _) => ValueTask.FromResult(new OpenedHostProvider<Reader>(current, current.Release)), dispatcher: router));
                var receipt = await router.ForSubmission(key, route).Dispatch(new ActorRoute<__DSharp_Unit, T>(key), default);
                var executor = new ActorSqliteTargetedExecutor<Reader, __DSharp_Unit, T>(host, intake, Lease);
                var exit = Assert.IsType<ActorSqliteAttemptExit>((await executor.TryRunAsync(receipt.InvocationId!.Value.ToString("D"))).Exit);
                Assert.Equal(ActorSqliteExitDisposition.Completed, exit.Disposition);
                Assert.Equal(payload, exit.Completion!.Payload);
            }
            finally { await host.StopAsync(); }
        }
    }

    private static async Task<ReadyHost> Ready(ActorSqliteTargetedIntake intake, Provider provider,
        string implementation = Selected, string inputField = "number")
    {
        var input = new JsonScalarRecordSchema([new(inputField, JsonRecordFieldKind.Integer)]);
        var success = new JsonScalarRecordSchema([new("code", JsonRecordFieldKind.Integer)]);
        var error = new JsonScalarRecordSchema([new("reason", JsonRecordFieldKind.String)]);
        var route = new Route("DurableGenerated.Worker", "worker", implementation,
            TargetedJsonContract<Request>.InputRecord("input", input, message => [message.number], json => new((int)json.ValueAt(0)!)),
            TargetedJsonContract<Answer>.Result("answer", success, error, answer => Project(answer, success, error)));
        var router = new Router(App, route, intake);
        var host = new Host();
        var settings = new ConfigurationRegistration(new([]), [new("default", null)], [], defaults: "{}"u8.ToArray());
        var started = await host.StartAsync(provider, current =>
        {
            var config = new __DSharp_Hosting.ApplicationConfig();
            DurableGenerated.configure(config, current);
            var declaration = config.GetDeclaration<Reader, Request, Answer>();
            var recipe = declaration.Recipe;
            return new(recipe.Target, recipe.ResourceInterface, declaration.Provider, recipe.RequiresDispatcher, recipe.CreateActor, recipe.InvokeHandle)
            {
                AcquireAttemptResource = static (shared, scope, token) => scope.AcquireAsync<Reader>(
                    _ => ValueTask.FromResult<Reader>(new ScopedReader((Provider)shared)), reader => ((ScopedReader)reader).Release(), token)
            };
        }, settings, "default", [], (current, _, _) => ValueTask.FromResult(new OpenedHostProvider<Reader>(current, current.Release)), dispatcher: router);
        Assert.Null(started);
        return new(host, provider, router, route, new(host, intake, Lease));
    }

    private static (bool, JsonScalarRecord) Project(Answer answer, JsonScalarRecordSchema success, JsonScalarRecordSchema error) =>
        answer.__dsharp_tag == 0
            ? (true, JsonScalarRecord.Create(success, [answer.__dsharp_case_0_item_0.code], [true]))
            : (false, JsonScalarRecord.Create(error, [answer.__dsharp_case_1_item_0.reason], [true]));

    private static async Task<string> Submit(ReadyHost app, string submission, int number)
    {
        var receipt = await DurableGenerated.submit(app.Router.ForSubmission(submission, app.Route), new Request(number));
        return receipt.InvocationId!.Value.ToString("D");
    }

    private static void FaultStage(NormalizedFaultObservation observation, string classification)
    {
        Assert.Equal(classification, observation.Classification);
        Assert.Empty(observation.Diagnostic);
        Assert.Empty(observation.Metadata);
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static ActorSqliteTargetedIntake Open(string path, Clock clock) => new(path, App, TimeSpan.FromDays(1), clock);

    private sealed record ReadyHost(Host Host, Provider Provider, Router Router, Route Route, Executor Worker) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await Host.StopAsync();
    }

    private sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>, Reader
    {
        internal Func<int, Task<int>> Read { get; init; } = Task.FromResult;
        internal int? FailReleaseFor { get; init; }
        internal int Acquisitions;
        internal int Reads;
        internal int AttemptReleases;
        internal int HostReleases;
        public Task<int> __dsharp_method_read(int value) => throw new InvalidOperationException("A shared provider entered Handle directly.");
        internal ValueTask Release() { Interlocked.Increment(ref HostReleases); return ValueTask.CompletedTask; }
    }

    private sealed class ScopedReader : Reader
    {
        private readonly Provider owner;
        private int? observed;

        public ScopedReader(Provider owner)
        {
            this.owner = owner;
            Interlocked.Increment(ref owner.Acquisitions);
        }

        public Task<int> __dsharp_method_read(int value)
        {
            if (observed.HasValue) throw new InvalidOperationException("The scoped reader was reused.");
            observed = value;
            Interlocked.Increment(ref owner.Reads);
            return owner.Read(value);
        }

        internal ValueTask Release()
        {
            Interlocked.Increment(ref owner.AttemptReleases);
            return owner.FailReleaseFor.HasValue && owner.FailReleaseFor == observed
                ? ValueTask.FromException(new IOException("private cleanup text")) : ValueTask.CompletedTask;
        }
    }

    private sealed class Clock : TimeProvider
    {
        private long ticks = Start.UtcTicks;
        internal void Set(long value) => Interlocked.Exchange(ref ticks, value);
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
    }

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("ds-exec-");
        internal string Path => System.IO.Path.Combine(directory.FullName, "actors.db");
        internal StoreFile() => ActorSqliteDatabase.OpenAndBind(Path, App).Dispose();

        internal object? Value(string invocation, string column)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT {column} FROM actor_invocation_lifecycle WHERE invocation_id = $invocation";
            command.Parameters.AddWithValue("$invocation", invocation);
            return command.ExecuteScalar();
        }

        internal void DamagePayload(string invocation)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE actor_submissions SET payload = $malformed WHERE submission_id =
                    (SELECT submission_id FROM actor_invocations WHERE invocation_id = $invocation)
                """;
            command.Parameters.AddWithValue("$invocation", invocation);
            command.Parameters.AddWithValue("$malformed", "{\"number\":\"private payload\"}"u8.ToArray());
            Assert.Equal(1, command.ExecuteNonQuery());
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
