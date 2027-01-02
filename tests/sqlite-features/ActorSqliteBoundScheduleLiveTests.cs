using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteBoundScheduleLiveTests
{
    private const string App = "checked-live-schedule";
    private const string Target = "orders";
    private const string Implementation = "orders.default";
    private const string Name = "nightly";
    private const string RouteKey = "Demo.Orders";
    private const string ChildDirectory = "DSHARP_SQLITE_LIVE_SCHEDULE_CHILD_DIRECTORY";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly DateTimeOffset Activation = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset RecoveryCutoff = Activation.AddMinutes(3);
    private static readonly DateTimeOffset FirstBoundary = Activation.AddMinutes(5);
    private static readonly DateTimeOffset Cutoff = Activation.AddMinutes(8);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(45);
    private static readonly ActorSqliteRetryPolicy Retry = new(3, TimeSpan.FromSeconds(7), true);

    [Fact]
    public async Task ReopenedHostCommitsLivePrefixesAndRetriesTheOriginalQueueInvocation()
    {
        using var file = new StoreFile();
        await Recover(file);

        await using (var first = await Start(file))
        {
            Assert.True(Complete(first.Begin()).Commit());
            Assert.Equal((FirstBoundary, 2L), file.Progress());
            Assert.Equal(3, file.Occurrences().Length);
        }

        await using var host = await Start(file);
        Assert.True(Complete(host.Begin()).Commit());
        Assert.Equal((Activation.AddMinutes(7), 2L), file.Progress());
        Assert.True(Complete(host.Begin()).Commit());
        Assert.Equal((Cutoff, 2L), file.Progress());

        var noMatch = Cutoff.AddSeconds(30);
        Assert.True(Complete(host.Begin(cutoff: noMatch)).Commit());
        Assert.True(Complete(host.Begin()).Commit()); // An earlier cutoff keeps the persisted boundary.
        Assert.Equal((noMatch, 2L), file.Progress());
        var occurrences = file.Occurrences();
        Assert.Equal(Enumerable.Range(3, 6).Select(i => Activation.AddMinutes(i).UtcTicks),
            occurrences.Select(row => row.Ticks));
        AssertQueueCount(file, 6);
        foreach (var row in occurrences)
        {
            Assert.Equal((App, Name, "r1"), (row.App, row.Name, row.Revision));
            var work = Assert.IsType<ActorSqlitePinnedWork>(ActorSqlitePinnedWorkReader.Read(file.Path, App, row.Invocation));
            Assert.Equal((Target, Implementation, "dispatch"), (work.RequestedActorId, work.SelectedActorId, work.Operation));
            Assert.Equal(host.Contract, work.Contract);
            Assert.Equal("""{"amount":42}"""u8.ToArray(), work.Payload);
        }

        var last = occurrences[^1];
        var clock = new Clock(Cutoff.AddTicks(-1));
        var ownership = new ActorSqliteTargetedOwnership(file.Path, App, TimeSpan.FromSeconds(10), clock);
        Assert.Null(ownership.Claim(last.Invocation));
        clock.Now = Cutoff;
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
    public async Task SnapshotFencesRejectChangedProgressDiscardsBindingAndRetirement()
    {
        using var file = new StoreFile();
        await Recover(file);
        await using var first = await Start(file);
        await using var second = await Start(file);
        Assert.Throws<InvalidOperationException>(() => first.Begin(file.Intake()));

        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Commit(ActorSqliteScheduleStore.BoundLive scan)
        {
            await release.Task;
            return await Task.Run(() => scan.Commit());
        }

        var contenders = new[] { Commit(Complete(first.Begin())), Commit(Complete(second.Begin())) };
        release.SetResult();
        Assert.Single(await Task.WhenAll(contenders).WaitAsync(Deadline), succeeded => succeeded);

        var stale = Complete(second.Begin());
        file.Query("UPDATE actor_schedule_state SET discarded_count = 3");
        Assert.False(stale.Commit());
        file.Query("UPDATE actor_schedule_state SET discarded_count = 2");
        file.Query("""UPDATE actor_schedule_bindings SET payload = CAST('{"amount":17}' AS BLOB)""");
        Assert.False(stale.Commit());
        Assert.Throws<InvalidOperationException>(() => second.Begin());
        file.Query("""UPDATE actor_schedule_bindings SET payload = CAST('{"amount":42}' AS BLOB), max_attempts = 4""");
        Assert.False(stale.Commit());
        file.Query("UPDATE actor_schedule_bindings SET max_attempts = 3");

        Assert.Equal((FirstBoundary, 2L), file.Progress());
        Assert.True(first.Deactivate());
        Assert.False(stale.Commit());
        Assert.Null(file.Store.Read(Name));
        Assert.Equal(3, file.Occurrences().Length);
        AssertQueueCount(file, 3);
    }

    [Fact]
    public async Task CancellationOrFailedInsertionLeavesThePreviousPrefixIntact()
    {
        using var file = new StoreFile();
        await Recover(file);
        await using var host = await Start(file);
        var incomplete = host.Begin();
        Assert.False(incomplete.Advance(2));
        Assert.Throws<InvalidOperationException>(() => incomplete.Commit());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => incomplete.Advance(2, cancellation.Token));
        Assert.Throws<InvalidOperationException>(() => incomplete.Commit());

        using var transactionCancellation = new CancellationTokenSource();
        var store = new ActorSqliteScheduleStore(file.Path, App, beforeCommit: transactionCancellation.Cancel);
        var cancelled = Complete(host.BeginAtStore(store));
        Assert.Throws<OperationCanceledException>(() => cancelled.Commit(transactionCancellation.Token));
        AssertRecoveredOnly(file);

        file.Query("""
            CREATE TRIGGER fail_second_live_occurrence BEFORE INSERT ON actor_schedule_occurrences
              WHEN (SELECT count(*) FROM actor_schedule_occurrences) = 2
            BEGIN SELECT RAISE(ABORT, 'second live occurrence failed'); END;
            """);
        var batch = Complete(host.Begin());
        Assert.Contains("second live occurrence failed", Assert.Throws<SqliteException>(() => batch.Commit()).Message);
        AssertRecoveredOnly(file);
        file.Query("DROP TRIGGER fail_second_live_occurrence");
        Assert.True(batch.Commit());
        Assert.Equal((FirstBoundary, 2L), file.Progress());
        AssertQueueCount(file, 3);
    }

    [Fact]
    public Task ProcessDeathBeforeCommitLeavesRecoveryProgress() => CrashAtCommit(after: false);

    [Fact]
    public Task ProcessDeathAfterCommitKeepsTheWholeLivePrefix() => CrashAtCommit(after: true);

    private static async Task CrashAtCommit(bool after)
    {
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } directory)
        {
            using var existing = new StoreFile(directory);
            await using var writer = await Start(existing);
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
        await Recover(file);
        var name = after ? nameof(ProcessDeathAfterCommitKeepsTheWholeLivePrefix) : nameof(ProcessDeathBeforeCommitLeavesRecoveryProgress);
        var type = typeof(ActorSqliteBoundScheduleLiveTests);
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "vstest", type.Assembly.Location, $"--TestCaseFilter:FullyQualifiedName={type.FullName}.{name}" }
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
        var boundary = after ? FirstBoundary : RecoveryCutoff;
        Assert.Equal((boundary, 2L), file.Progress());
        var committed = file.Occurrences();
        Assert.Equal(after ? 3 : 1, committed.Length);
        AssertQueueCount(file, committed.Length);

        await using var reopened = await Start(file);
        Assert.True(Complete(reopened.Begin(cutoff: FirstBoundary)).Commit());
        Assert.Equal((FirstBoundary, 2L), file.Progress());
        AssertQueueCount(file, 3);
        var occurrences = file.Occurrences();
        Assert.Equal(Enumerable.Range(3, 3).Select(i => Activation.AddMinutes(i).UtcTicks),
            occurrences.Select(row => row.Ticks));
        Assert.Equal(committed, occurrences.Take(committed.Length));
    }

    private static async Task Recover(StoreFile file)
    {
        await using var host = await Start(file);
        host.Initialize();
        var scan = host.Recovery();
        while (!scan.Advance(4)) { }
        Assert.True(scan.Commit());
        AssertRecoveredOnly(file);
    }

    private static ActorSqliteScheduleStore.BoundLive Complete(ActorSqliteScheduleStore.BoundLive scan)
    {
        while (!scan.Advance(2)) { }
        return scan;
    }

    private static void AssertRecoveredOnly(StoreFile file)
    {
        Assert.Equal((RecoveryCutoff, 2L), file.Progress());
        Assert.Equal(RecoveryCutoff.UtcTicks, Assert.Single(file.Occurrences()).Ticks);
        AssertQueueCount(file, 1);
    }

    private static void AssertQueueCount(StoreFile file, int count)
    {
        Assert.Equal(count, file.Count("actor_invocations"));
        Assert.Equal(count, file.Count("actor_submissions"));
        Assert.Equal(count, file.Count("actor_invocation_retry_policies"));
    }

    private static async Task<ReadyHost> Start(StoreFile file)
    {
        var provider = new Provider();
        var intake = file.Intake();
        var declaration = New(Core("CheckedHostDeclaration`3", typeof(IProvider), typeof(Message), typeof(int)),
            RouteKey, "Provider", provider, false,
            (Func<IProvider, object?, object>)((_, _) => throw new InvalidOperationException("Scheduling created an actor.")),
            (Func<object, Message, Task<int>>)((_, _) => throw new InvalidOperationException("Scheduling invoked an actor.")));
        declaration.GetType().GetProperty("DefaultActorType", Members)!.SetValue(declaration, typeof(Actor));
        var descriptor = Core("CheckedHostCronDescriptor");
        declaration.GetType().GetProperty("CronDescriptors", Members)!.SetValue(declaration,
            TypedArray(descriptor, New(descriptor, Name, typeof(Actor), typeof(Message), "* * * * *")));

        var scalar = Core("TargetedJsonContract`1", typeof(int)).GetMethod("Scalar", Members)!;
        var inputRecord = Core("TargetedJsonContract`1", typeof(Message)).GetMethod("InputRecord", Members)!;
        var materializer = inputRecord.GetParameters()[3].ParameterType;
        var record = Expression.Parameter(materializer.GetMethod("Invoke")!.GetParameters()[0].ParameterType);
        var amount = Expression.Convert(Expression.Call(record, record.Type.GetMethod("ValueAt", Members)!,
            Expression.Constant(0)), typeof(int));
        var createMessage = Expression.Lambda(materializer,
            Expression.New(typeof(Message).GetConstructor([typeof(int)])!, amount), record).Compile();
        var input = Call(inputRecord, null, "input", Schema("amount"),
            (Func<Message, object?[]>)(message => [message.Amount]), createMessage);
        var route = New(Core("TargetedIntakeRoute`2", typeof(Message), typeof(int)), RouteKey, Target, Implementation,
            input, Call(scalar, null, "result", false));
        var checkedRoute = New(Core("CheckedTargetedRoute`2", typeof(Message), typeof(int)), route, null);
        var dispatcher = New(Core("CheckedTargetedDispatcher"), App, intake, TypedArray(Core("CheckedTargetedRoute"), checkedRoute));
        var type = Core("CheckedHostSchedule");
        var runOnce = Core("ScheduleRecoveryPolicy").GetProperty("RunOnce", Members)!.GetValue(null);
        var schedule = New(type, Name, "r1", RouteKey, Target, typeof(Actor), Name, new Message(42), Activation, runOnce);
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

        internal ActorSqliteScheduleStore.BoundRecovery Recovery() =>
            Assert.IsType<ActorSqliteScheduleStore.BoundRecovery>(Call(IntakeMethod("BeginScheduleRecovery"),
                Intake, Host, Name, RecoveryCutoff, CancellationToken.None));

        internal ActorSqliteScheduleStore.BoundLive Begin(ActorSqliteTargetedIntake? intake = null, DateTimeOffset? cutoff = null) =>
            Assert.IsType<ActorSqliteScheduleStore.BoundLive>(Call(IntakeMethod("BeginLiveSchedule"),
                intake ?? Intake, Host, Name, cutoff ?? Cutoff, 2, CancellationToken.None));

        internal ActorSqliteScheduleStore.BoundLive BeginAtStore(ActorSqliteScheduleStore store)
        {
            var binding = Call(Host.GetType().GetMethod("GetSchedule", Members)!, Host, Name, Intake);
            return (ActorSqliteScheduleStore.BoundLive)New(typeof(ActorSqliteScheduleStore.BoundLive),
                store, binding, Retry, Cutoff, 2, CancellationToken.None);
        }

        internal bool Deactivate() =>
            Assert.IsType<bool>(Call(IntakeMethod("DeactivateSchedule"), Intake, Host, Name, Cutoff, CancellationToken.None));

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
                owned = System.IO.Directory.CreateTempSubdirectory("dsharp-live-schedule-");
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
