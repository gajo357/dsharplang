using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteBoundScheduleRecoveryTests
{
    private const string App = "checked-schedule-recovery";
    private const string Target = "orders";
    private const string Implementation = "orders.default";
    private const string Name = "nightly";
    private const string RouteKey = "Demo.Orders";
    private const string ChildDirectory = "DSHARP_SQLITE_BOUND_SCHEDULE_CHILD_DIRECTORY";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly DateTimeOffset Activation = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Cutoff = Activation.AddMinutes(3);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(45);
    private static readonly ActorSqliteRetryPolicy Retry = new(3, TimeSpan.FromSeconds(7), true);

    [Theory]
    [InlineData("Skip", 0, 3)]
    [InlineData("RunOnce", 1, 2)]
    [InlineData("CatchUp", 2, 1)]
    public async Task ReopenedHostCommitsPolicyAndExactStoredQueueInputs(string policy, int retained, long discarded)
    {
        using var file = new StoreFile();
        await using (var initial = await Start(file, policy)) initial.Initialize();
        await using var host = await Start(file, policy);
        var scan = Complete(host.Begin());
        Assert.True(scan.Commit());
        Assert.False(scan.Commit());
        Assert.True(Complete(host.Begin()).Commit());
        Assert.Equal((Cutoff, discarded), file.Progress());

        var occurrences = file.Occurrences();
        Assert.Equal(Enumerable.Range(1, retained).Select(i => Cutoff.AddMinutes(i - retained).UtcTicks),
            occurrences.Select(row => row.Ticks));
        Assert.Equal(retained, file.Count("actor_invocations"));
        Assert.Equal(retained, file.Count("actor_submissions"));
        Assert.Equal(retained, file.Count("actor_invocation_retry_policies"));
        foreach (var occurrence in occurrences)
        {
            Assert.Equal((App, Name, "r1"), (occurrence.App, occurrence.Name, occurrence.Revision));
            var work = Assert.IsType<ActorSqlitePinnedWork>(ActorSqlitePinnedWorkReader.Read(file.Path, App, occurrence.Invocation));
            Assert.Equal((Target, Implementation, "dispatch"), (work.RequestedActorId, work.SelectedActorId, work.Operation));
            Assert.Null(work.ParentInvocationId);
            Assert.Null(work.PublicationId);
            Assert.Equal(host.Contract, work.Contract);
            Assert.Equal("""{"amount":42}"""u8.ToArray(), work.Payload);
        }
        if (retained == 0) return;

        Assert.Equal(3L, file.Query("SELECT DISTINCT max_attempts FROM actor_invocation_retry_policies"));
        Assert.Equal(Retry.Delay.Ticks, file.Query("SELECT DISTINCT delay_ticks FROM actor_invocation_retry_policies"));
        Assert.Equal(1L, file.Query("SELECT DISTINCT retry_effects FROM actor_invocation_retry_policies"));
        var last = occurrences[^1];
        var clock = new Clock(Cutoff);
        var ownership = new ActorSqliteTargetedOwnership(file.Path, App, TimeSpan.FromSeconds(10), clock);
        var lease = Assert.IsType<ActorSqliteClaim>(ownership.Claim(last.Invocation)).Lease;
        clock.Now = new(lease.UntilUtcTicks, TimeSpan.Zero);
        Assert.True(ownership.RecoverExpired(lease));
        Assert.Null(ownership.Claim(last.Invocation));
        clock.Now += Retry.Delay;
        var retry = Assert.IsType<ActorSqliteClaim>(ownership.Claim(last.Invocation)).Lease;
        Assert.NotEqual(lease.AttemptId, retry.AttemptId);
        Assert.Equal(last.Invocation, retry.InvocationId);
        Assert.Equal(occurrences, file.Occurrences());
    }

    [Fact]
    public async Task RefusesMissingLegacyChangedOrForeignHostBindings()
    {
        using var file = new StoreFile();
        await using var host = await Start(file);
        Assert.EndsWith("missing stored definition.", Assert.Throws<InvalidOperationException>(() => host.Begin()).Message);
        Assert.EndsWith("this SQLite intake.", Assert.Throws<InvalidOperationException>(() =>
            host.Begin(file.Intake())).Message);
        host.Initialize();
        await using var changed = await Start(file, amount: 1234567);
        var error = Assert.Throws<InvalidOperationException>(() => changed.Begin());
        Assert.EndsWith("payload.", error.Message);
        Assert.DoesNotContain("1234567", error.Message);
        Assert.Equal((Activation, 0L), file.Progress());

        using var legacyFile = new StoreFile();
        // Preserve a calendar-only row from the existing entry point.
        Call(typeof(ActorSqliteScheduleStore).GetMethod("Initialize", Members)!, legacyFile.Store,
            Name, "r1", "* * * * *", null, null, Policy("RunOnce"), Activation);
        await using var legacy = await Start(legacyFile);
        Assert.EndsWith("missing stored queue binding.", Assert.Throws<InvalidOperationException>(() => legacy.Begin()).Message);
        Assert.Equal((Activation, 0L), legacyFile.Progress());
        Assert.Equal(0, file.Count("actor_invocations"));
        Assert.Equal(0, legacyFile.Count("actor_invocations"));

        await host.DisposeAsync();
        Assert.Throws<InvalidOperationException>(() => host.Begin());
    }

    [Fact]
    public async Task CompetingScansAndRemovalFenceStaleWriters()
    {
        using var file = new StoreFile();
        await using var first = await Start(file);
        await using var second = await Start(file);
        first.Initialize();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Commit(ActorSqliteScheduleStore.BoundRecovery scan)
        {
            await release.Task;
            return await Task.Run(() => scan.Commit());
        }

        var contenders = new[] { Commit(Complete(first.Begin())), Commit(Complete(second.Begin())) };
        release.SetResult();
        Assert.Single(await Task.WhenAll(contenders).WaitAsync(Deadline), committed => committed);
        Assert.Equal((Cutoff, 2L), file.Progress());
        var occurrence = Assert.Single(file.Occurrences());
        var future = Complete(second.Begin(cutoff: Cutoff.AddMinutes(2)));
        Assert.True(file.Store.Deactivate(Name, "r1", Cutoff));
        Assert.False(future.Commit());
        Assert.Null(file.Store.Read(Name));
        Assert.Equal(occurrence, Assert.Single(file.Occurrences()));
        Assert.Equal(1, file.Count("actor_invocations"));
    }

    [Fact]
    public async Task CommitRechecksStoredBytesAndRetryAgainstSnapshot()
    {
        using var file = new StoreFile();
        await using var host = await Start(file);
        host.Initialize();
        var stale = Complete(host.Begin());
        file.Query("""UPDATE actor_schedule_bindings SET payload = CAST('{"amount":17}' AS BLOB)""");
        Assert.False(stale.Commit());
        file.Query("""UPDATE actor_schedule_bindings SET payload = CAST('{"amount":42}' AS BLOB), max_attempts = 4""");
        Assert.False(stale.Commit());
        Assert.Equal((Activation, 0L), file.Progress());
        Assert.Empty(file.Occurrences());
        Assert.Equal(0, file.Count("actor_invocations"));
    }

    [Fact]
    public async Task CancelledOrFailedBatchLeavesTheOriginalState()
    {
        using var file = new StoreFile();
        await using var host = await Start(file, "CatchUp");
        host.Initialize();
        var incomplete = host.Begin();
        Assert.False(incomplete.Advance(1));
        Assert.Throws<InvalidOperationException>(() => incomplete.Commit());
        using var cancellation = new CancellationTokenSource();
        var store = new ActorSqliteScheduleStore(file.Path, App, beforeCommit: cancellation.Cancel);
        var cancelled = Complete(host.BeginAtStore(store));
        Assert.Throws<OperationCanceledException>(() => cancelled.Commit(cancellation.Token));
        AssertUncommitted(file);

        file.Query("""
            CREATE TRIGGER fail_second_bound_occurrence BEFORE INSERT ON actor_schedule_occurrences
              WHEN (SELECT count(*) FROM actor_schedule_occurrences) = 1
            BEGIN SELECT RAISE(ABORT, 'second occurrence failed'); END;
            """);
        Assert.Contains("second occurrence failed",
            Assert.Throws<SqliteException>(() => Complete(host.Begin()).Commit()).Message);
        AssertUncommitted(file);
        file.Query("DROP TRIGGER fail_second_bound_occurrence");
        Assert.True(Complete(host.Begin()).Commit());
        Assert.Equal((Cutoff, 1L), file.Progress());
        Assert.Equal(2, file.Occurrences().Length);
    }

    [Fact]
    public Task ProcessDeathBeforeCommitLeavesTheOriginalState() => CrashAtCommit(false);

    [Fact]
    public Task ProcessDeathAfterCommitKeepsEveryOccurrence() => CrashAtCommit(true);

    private static async Task CrashAtCommit(bool after)
    {
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } directory)
        {
            using var existing = new StoreFile(directory);
            await using var writer = await Start(existing, "CatchUp");
            void Pause()
            {
                File.WriteAllText(Path.Combine(directory, "paused"), "ready");
                using var never = new ManualResetEventSlim();
                Assert.True(never.Wait(TimeSpan.FromMinutes(1)), "Parent did not stop the writer.");
            }

            var store = new ActorSqliteScheduleStore(existing.Path, App, beforeCommit: after ? null : Pause,
                afterCommit: after ? Pause : null);
            Complete(writer.BeginAtStore(store)).Commit();
            throw new InvalidOperationException("The writer returned an acknowledgement.");
        }

        using var file = new StoreFile();
        await using (var initial = await Start(file, "CatchUp")) initial.Initialize();
        var name = after ? nameof(ProcessDeathAfterCommitKeepsEveryOccurrence) : nameof(ProcessDeathBeforeCommitLeavesTheOriginalState);
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "vstest", typeof(ActorSqliteBoundScheduleRecoveryTests).Assembly.Location,
                $"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteBoundScheduleRecoveryTests).FullName}.{name}" }
        };
        start.Environment[ChildDirectory] = file.Directory;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        var marker = Path.Combine(file.Directory, "paused");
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
        Assert.Equal((after ? Cutoff : Activation, after ? 1L : 0L), file.Progress());
        Assert.Equal(after ? 2 : 0, file.Count("actor_invocations"));
        Assert.Equal(after ? 2 : 0, file.Count("actor_submissions"));
        Assert.Equal(after ? 2 : 0, file.Count("actor_invocation_retry_policies"));
        var committed = file.Occurrences();
        Assert.Equal(after ? 2 : 0, committed.Length);

        await using var reopened = await Start(file, "CatchUp");
        Assert.True(Complete(reopened.Begin()).Commit());
        Assert.Equal((Cutoff, 1L), file.Progress());
        Assert.Equal(2, file.Occurrences().Length);
        if (after) Assert.Equal(committed, file.Occurrences());
    }

    private static void AssertUncommitted(StoreFile file)
    {
        Assert.Equal((Activation, 0L), file.Progress());
        Assert.Equal(0, file.Count("actor_invocations"));
        Assert.Equal(0, file.Count("actor_submissions"));
        Assert.Equal(0, file.Count("actor_invocation_retry_policies"));
        Assert.Empty(file.Occurrences());
    }

    private static ActorSqliteScheduleStore.BoundRecovery Complete(ActorSqliteScheduleStore.BoundRecovery scan)
    {
        while (!scan.Advance(2)) { }
        return scan;
    }

    // These tests use the real checked host despite the runtime types being internal.
    private static async Task<ReadyHost> Start(StoreFile file, string policy = "RunOnce", int amount = 42)
    {
        var provider = new Provider();
        var intake = file.Intake();
        var declaration = New(Core("CheckedHostDeclaration`3", typeof(IProvider), typeof(Message), typeof(int)),
            RouteKey, "Provider", provider, false,
            (Func<IProvider, object?, object>)((_, _) => throw new InvalidOperationException("Recovery created an actor.")),
            (Func<object, Message, Task<int>>)((_, _) => throw new InvalidOperationException("Recovery invoked an actor.")));
        declaration.GetType().GetProperty("DefaultActorType", Members)!.SetValue(declaration, typeof(Actor));
        var descriptor = Core("CheckedHostCronDescriptor");
        declaration.GetType().GetProperty("CronDescriptors", Members)!.SetValue(declaration,
            TypedArray(descriptor, New(descriptor, Name, typeof(Actor), typeof(Message), "* * * * *")));

        var scalar = Core("TargetedJsonContract`1", typeof(int)).GetMethod("Scalar", Members)!;
        var inputRecord = Core("TargetedJsonContract`1", typeof(Message)).GetMethod("InputRecord", Members)!;
        var materializer = inputRecord.GetParameters()[3].ParameterType;
        var record = Expression.Parameter(materializer.GetMethod("Invoke")!.GetParameters()[0].ParameterType);
        var amountValue = Expression.Convert(Expression.Call(record, record.Type.GetMethod("ValueAt", Members)!,
            Expression.Constant(0)), typeof(int));
        var materialize = Expression.Lambda(materializer,
            Expression.New(typeof(Message).GetConstructor([typeof(int)])!, amountValue), record).Compile();
        var input = Call(inputRecord, null, "input", Schema("amount"),
            (Func<Message, object?[]>)(value => [value.Amount]), materialize);
        var route = New(Core("TargetedIntakeRoute`2", typeof(Message), typeof(int)), RouteKey, Target, Implementation,
            input, Call(scalar, null, "result", false));
        var checkedRoute = New(Core("CheckedTargetedRoute`2", typeof(Message), typeof(int)), route, null);
        var dispatcher = New(Core("CheckedTargetedDispatcher"), App, intake, TypedArray(Core("CheckedTargetedRoute"), checkedRoute));
        var type = Core("CheckedHostSchedule");
        var schedule = New(type, Name, "r1", RouteKey, Target, typeof(Actor), Name, new Message(amount), Activation, Policy(policy));
        var set = New(Core("CheckedHostScheduleSet"), App, intake, TypedArray(type, schedule));
        var host = New(Core("CheckedApplicationHost`1", typeof(IProvider)));
        var start = host.GetType().GetMethod("StartRoutesWithSchedulesAsync", Members)!.MakeGenericMethod(typeof(Provider));
        var parameters = start.GetParameters();
        var routes = TypedArray(Core("CheckedHostRegistration`1", typeof(IProvider)), declaration);
        var opened = New(Core("OpenedHostProvider`1", typeof(IProvider)), provider, (Func<ValueTask>)(() => ValueTask.CompletedTask));
        var ready = (Task)Call(start, host, provider, ConstantDelegate(parameters[1].ParameterType, routes),
            Settings(), "default", Array.Empty<KeyValuePair<string, string>>(),
            ConstantDelegate(parameters[5].ParameterType, New(parameters[5].ParameterType.GetMethod("Invoke")!.ReturnType, opened)),
            set, CancellationToken.None, dispatcher)!;
        await ready;
        Assert.Null(ready.GetType().GetProperty("Result")!.GetValue(ready));
        var contract = (ReadOnlyMemory<byte>)route.GetType().GetProperty("ContractMetadata", Members)!.GetValue(route)!;
        return new(host, intake, contract.ToArray());
    }

    private sealed record ReadyHost(object Host, ActorSqliteTargetedIntake Intake, byte[] Contract) : IAsyncDisposable
    {
        internal void Initialize() => Call(IntakeMethod("InitializeSchedule"), Intake, Host, Name, CancellationToken.None);

        internal ActorSqliteScheduleStore.BoundRecovery Begin(ActorSqliteTargetedIntake? intake = null, DateTimeOffset? cutoff = null) =>
            Assert.IsType<ActorSqliteScheduleStore.BoundRecovery>(Call(IntakeMethod("BeginScheduleRecovery"),
                intake ?? Intake, Host, Name, cutoff ?? Cutoff, CancellationToken.None));

        internal ActorSqliteScheduleStore.BoundRecovery BeginAtStore(ActorSqliteScheduleStore store)
        {
            var binding = Call(Host.GetType().GetMethod("GetSchedule", Members)!, Host, Name, Intake);
            return (ActorSqliteScheduleStore.BoundRecovery)New(typeof(ActorSqliteScheduleStore.BoundRecovery),
                store, binding, Retry, Cutoff, CancellationToken.None);
        }

        public async ValueTask DisposeAsync() => await (Task)Call(Host.GetType().GetMethod("StopAsync", Members)!, Host)!;

        private static MethodInfo IntakeMethod(string name) => typeof(ActorSqliteTargetedIntake)
            .GetMethod(name, Members)!.MakeGenericMethod(typeof(IProvider));
    }

    private static object Settings()
    {
        var constructor = Core("ConfigurationRegistration").GetConstructors(Members).Single();
        var parameters = constructor.GetParameters();
        var profile = parameters[1].ParameterType.GetGenericArguments().Single();
        var profiles = TypedArray(profile, New(profile, "default", null));
        var bindings = TypedArray(parameters[2].ParameterType.GetGenericArguments().Single());
        var settings = Expression.New(constructor, Expression.Constant(Schema()),
            Expression.Convert(Expression.Constant(profiles), parameters[1].ParameterType),
            Expression.Convert(Expression.Constant(bindings), parameters[2].ParameterType),
            Expression.Default(parameters[3].ParameterType),
            Expression.Convert(Expression.Constant((ReadOnlyMemory<byte>)"{}"u8.ToArray()), parameters[4].ParameterType),
            Expression.Default(parameters[5].ParameterType));
        return Expression.Lambda<Func<object>>(settings).Compile()();
    }

    private static object Schema(string? name = null)
    {
        var field = Core("JsonRecordField");
        return New(Core("JsonScalarRecordSchema"), name is null ? TypedArray(field) :
            TypedArray(field, New(field, name, Enum.Parse(Core("JsonRecordFieldKind"), "Integer"), false, null, null)));
    }

    private static Delegate ConstantDelegate(Type type, object value)
    {
        var invoke = type.GetMethod("Invoke")!;
        return Expression.Lambda(type, Expression.Constant(value, invoke.ReturnType),
            invoke.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType))).Compile();
    }

    private static object Policy(string name)
    {
        var policy = Core("ScheduleRecoveryPolicy");
        return name == "CatchUp" ? Call(policy.GetMethod(name, Members)!, null, 2, TimeSpan.FromDays(1))!
            : policy.GetProperty(name, Members)!.GetValue(null)!;
    }

    private static Type Core(string name, params Type[] arguments)
    {
        var type = typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;
        return arguments.Length == 0 ? type : type.MakeGenericType(arguments);
    }

    private static object New(Type type, params object?[] args) => Activator.CreateInstance(type, Members, null, args, null)!;

    private static object? Call(MethodInfo method, object? instance, params object?[] arguments)
    {
        try { return method.Invoke(instance, arguments); }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private static Array TypedArray(Type type, params object[] values)
    {
        var array = Array.CreateInstance(type, values.Length);
        for (var i = 0; i < values.Length; i++) array.SetValue(values[i], i);
        return array;
    }

    private interface IProvider;
    private sealed class Provider : IProvider;
    private sealed class Actor;
    private sealed record Message(int Amount);
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record Occurrence(string App, string Name, string Revision, long Ticks, string Invocation);

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo? owned;

        internal StoreFile(string? directory = null)
        {
            if (directory is null)
                owned = System.IO.Directory.CreateTempSubdirectory("dsharp-bound-schedule-");
            Directory = directory ?? owned!.FullName;
            if (owned is not null) ActorSqliteDatabase.OpenAndBind(Path, App).Dispose();
        }

        internal string Directory { get; }
        internal string Path => System.IO.Path.Combine(Directory, "actors.db");
        internal ActorSqliteScheduleStore Store => new(Path, App);
        internal ActorSqliteTargetedIntake Intake() => new(Path, App, TimeSpan.FromDays(1),
            retryPolicies: new Dictionary<string, ActorSqliteRetryPolicy> { [Target] = Retry });

        internal (DateTimeOffset Progress, long Discarded) Progress()
        {
            var state = Assert.IsType<ActorSqliteScheduleState>(Store.Read(Name));
            return (state.Progress, state.DiscardedCount);
        }

        internal int Count(string table) => checked((int)Assert.IsType<long>(Query($"SELECT count(*) FROM {table}")));

        internal object? Query(string sql)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar();
        }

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
                rows.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt64(3),
                    reader.GetString(4)));
            return rows.ToArray();
        }

        public void Dispose() => owned?.Delete(recursive: true);
    }
}
