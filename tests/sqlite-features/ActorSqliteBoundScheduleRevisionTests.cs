using System.Diagnostics;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteBoundScheduleRevisionTests
{
    private const string App = "schedule-revision-app";
    private const string Name = "billing";
    private const string Route = "Demo.Billing";
    private const string ChildDirectory = "DSHARP_BOUND_REVISION_CHILD";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly DateTimeOffset Activation = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Boundary = Activation.AddMinutes(3);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(45);
    private static readonly Revision Old = new(Name, "r1", "old-target", "old-actor", 17,
        new(3, TimeSpan.FromSeconds(7), true), Activation);
    private static readonly Revision Next = new(Name, "r2", "new-target", "new-actor", 42,
        new(5, TimeSpan.FromSeconds(11), false), Boundary);

    [Fact]
    public async Task OldBindingOwnsTheBoundaryAndReplacementOwnsLaterInstantsAfterReopen()
    {
        using var file = new StoreFile();
        await using (var old = await Start(file, Old))
        await using (var next = await Start(file, Next))
        {
            old.Initialize();
            Assert.True(Complete(old.Begin(Activation.AddMinutes(1))).Commit());
            var stale = Complete(old.Begin(Boundary.AddMinutes(1)));
            Assert.True(next.Activate(Complete(old.Begin(Boundary))));
            Assert.False(stale.Commit());
            Assert.Throws<InvalidOperationException>(() => old.Begin(Boundary.AddMinutes(1)));
        }

        AssertReplacement(file, discarded: 1);
        AssertWork(file, Old, "r1", Activation.AddMinutes(1), Boundary);
        await using var reopened = await Start(file, Next);
        reopened.Initialize();
        Assert.True(Complete(reopened.Begin(Boundary.AddMinutes(1))).Commit());
        AssertWork(file, Next, "r2", Boundary.AddMinutes(1));
        Assert.Equal(3, file.Count("actor_invocations"));

        var oldInvocation = Assert.IsType<string>(file.Query("""
            SELECT invocation_id FROM actor_schedule_occurrences
            WHERE revision = 'r1' ORDER BY scheduled_utc_ticks DESC LIMIT 1
            """));
        var clock = new Clock(Boundary.AddMinutes(1));
        var queue = new ActorSqliteTargetedOwnership(file.Path, App, TimeSpan.FromSeconds(10), clock);
        var lease = Assert.IsType<ActorSqliteClaim>(queue.Claim(oldInvocation)).Lease;
        clock.Now = new(lease.UntilUtcTicks, TimeSpan.Zero);
        Assert.True(queue.RecoverExpired(lease));
        Assert.Null(queue.Claim(oldInvocation));
        clock.Now += Old.Retry.Delay;
        var retry = Assert.IsType<ActorSqliteClaim>(queue.Claim(oldInvocation)).Lease;
        Assert.Equal(lease.InvocationId, retry.InvocationId);
        Assert.NotEqual(lease.AttemptId, retry.AttemptId);
    }

    [Fact]
    public async Task RefusesWrongStoreNameBoundaryAndChangedOldBinding()
    {
        using var file = new StoreFile();
        using var foreignFile = new StoreFile();
        await using var old = await Start(file, Old);
        await using var next = await Start(file, Next);
        await using var foreign = await Start(foreignFile, Next);
        await using var wrongName = await Start(file, Next with { Name = "other" });
        await using var wrongBoundary = await Start(file, Next with { Activation = Boundary.AddTicks(1) });
        old.Initialize();

        Assert.Throws<InvalidOperationException>(() => next.Activate(old.Begin(Boundary)));
        var scan = Complete(old.Begin(Boundary));
        Assert.Throws<ArgumentException>(() => foreign.Activate(scan));
        Assert.Throws<InvalidOperationException>(() => next.Activate(scan, foreign.Intake));
        Assert.EndsWith("schedule name.", Assert.Throws<InvalidOperationException>(() => wrongName.Activate(scan)).Message);
        Assert.EndsWith("activation boundary.", Assert.Throws<InvalidOperationException>(() => wrongBoundary.Activate(scan)).Message);

        await using var backwards = await Start(file, Next with { Activation = Activation.AddTicks(-1) });
        Assert.False(backwards.Activate(Complete(old.Begin(Activation.AddTicks(-1)))));
        file.Query("UPDATE actor_schedule_bindings SET max_attempts = 9");
        Assert.False(next.Activate(scan));
        Assert.Equal(9L, file.Query("SELECT max_attempts FROM actor_schedule_bindings"));
        AssertOld(file);
    }

    [Fact]
    public async Task CompetingHandoffsWriteOneBatchAndRetiredIdentityStaysRetired()
    {
        using var file = new StoreFile();
        await using var old = await Start(file, Old);
        await using var next = await Start(file, Next);
        await using var competing = await Start(file, Next with { Id = "r3" });
        old.Initialize();
        var first = Complete(old.Begin(Boundary));
        var second = Complete(old.Begin(Boundary));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Activate(ReadyHost candidate, ActorSqliteScheduleStore.BoundRecovery scan)
        {
            await release.Task;
            return candidate.Activate(scan);
        }

        var handoffs = new[] { Activate(next, first), Activate(competing, second) };
        release.SetResult();
        var results = await Task.WhenAll(handoffs).WaitAsync(Deadline);
        Assert.Single(results, success => success);
        Assert.Equal(results[0] ? "r2" : "r3", file.Store.Read(Name)!.Definition.Revision);
        AssertWork(file, Old, "r1", Boundary);
        Assert.Equal(1, file.Count("actor_schedule_retired_revisions"));

        var cutoff = Boundary.AddMinutes(1);
        await using var reused = await Start(file, Old with { Activation = cutoff });
        var winner = results[0] ? next : competing;
        Assert.False(reused.Activate(Complete(winner.Begin(cutoff))));
        Assert.Equal(Boundary, file.Store.Read(Name)!.Progress);
        Assert.Equal(1, file.Count("actor_invocations"));
    }

    [Fact]
    public async Task BindingInsertFailureAndCancellationRollBackTheWholeHandoff()
    {
        using var file = new StoreFile();
        await using var old = await Start(file, Old);
        await using var next = await Start(file, Next);
        old.Initialize();
        var scan = Complete(old.Begin(Boundary));
        file.Query("""
            CREATE TRIGGER refuse_replacement BEFORE INSERT ON actor_schedule_bindings
            WHEN NEW.revision = 'r2'
            BEGIN SELECT RAISE(ABORT, 'replacement binding refused'); END;
            """);
        Assert.Contains("replacement binding refused", Assert.Throws<SqliteException>(() => next.Activate(scan)).Message);
        AssertOld(file);
        file.Query("DROP TRIGGER refuse_replacement");

        using var cancelled = new CancellationTokenSource();
        var store = new ActorSqliteScheduleStore(file.Path, App, beforeCommit: cancelled.Cancel);
        Assert.Throws<OperationCanceledException>(() => next.ActivateAt(store, scan, cancelled.Token));
        AssertOld(file);
        Assert.True(next.Activate(scan));
        AssertReplacement(file);
        AssertWork(file, Old, "r1", Boundary);
    }

    [Fact]
    public Task ProcessDeathBeforeCommitKeepsOldBinding() => CrashAtCommit(false);

    [Fact]
    public Task ProcessDeathAfterCommitKeepsReplacementAndOldQueueWork() => CrashAtCommit(true);

    private static async Task CrashAtCommit(bool after)
    {
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } directory)
        {
            using var existing = new StoreFile(directory);
            await using var old = await Start(existing, Old);
            await using var next = await Start(existing, Next);
            void Hold()
            {
                File.WriteAllText(Path.Combine(directory, "ready"), "ready");
                using var never = new ManualResetEventSlim();
                Assert.True(never.Wait(TimeSpan.FromMinutes(1)), "The parent did not stop the writer.");
            }
            var store = new ActorSqliteScheduleStore(existing.Path, App, beforeCommit: after ? null : Hold,
                afterCommit: after ? Hold : null);
            next.ActivateAt(store, Complete(old.Begin(Boundary)), CancellationToken.None);
            throw new InvalidOperationException("The writer returned before it was stopped.");
        }

        using var file = new StoreFile();
        await using (var old = await Start(file, Old)) old.Initialize();
        var test = after ? nameof(ProcessDeathAfterCommitKeepsReplacementAndOldQueueWork) :
            nameof(ProcessDeathBeforeCommitKeepsOldBinding);
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "vstest", typeof(ActorSqliteBoundScheduleRevisionTests).Assembly.Location,
                $"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteBoundScheduleRevisionTests).FullName}.{test}" }
        };
        start.Environment[ChildDirectory] = file.Directory;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        var marker = Path.Combine(file.Directory, "ready");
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
        await using var reopened = await Start(file, after ? Next : Old);
        reopened.Initialize();
        if (after)
        {
            AssertReplacement(file);
            AssertWork(file, Old, "r1", Boundary);
            Assert.Equal(1, file.Count("actor_invocations"));
            return;
        }
        AssertOld(file);
        await using var replacement = await Start(file, Next);
        Assert.True(replacement.Activate(Complete(reopened.Begin(Boundary))));
        AssertReplacement(file);
        AssertWork(file, Old, "r1", Boundary);
    }

    private static void AssertOld(StoreFile file)
    {
        var state = Assert.IsType<ActorSqliteScheduleState>(file.Store.Read(Name));
        Assert.Equal(("r1", Activation, 0L), (state.Definition.Revision, state.Progress, state.DiscardedCount));
        Assert.Equal("r1:" + Old.Target, file.Query("SELECT revision || ':' || target_id FROM actor_schedule_bindings"));
        Assert.Equal(0, file.Count("actor_schedule_retired_revisions"));
        Assert.Equal(0, file.Count("actor_schedule_occurrences"));
        Assert.Equal(0, file.Count("actor_invocations"));
        Assert.Equal(0, file.Count("actor_submissions"));
    }

    private static void AssertReplacement(StoreFile file, long discarded = 2)
    {
        var state = Assert.IsType<ActorSqliteScheduleState>(file.Store.Read(Name));
        Assert.Equal(("r2", Boundary, Boundary, 0L),
            (state.Definition.Revision, state.Definition.ActivatedAt, state.Progress, state.DiscardedCount));
        Assert.Equal("r2:" + Next.Target, file.Query("SELECT revision || ':' || target_id FROM actor_schedule_bindings"));
        Assert.Equal(discarded, file.Query("SELECT discarded_count FROM actor_schedule_retired_revisions"));
        Assert.Equal(Boundary.UtcTicks, file.Query("SELECT finalized_utc_ticks FROM actor_schedule_retired_revisions"));
    }

    private static void AssertWork(StoreFile file, Revision revision, string id, params DateTimeOffset[] expected)
    {
        using var connection = ActorSqliteDatabase.OpenBound(file.Path, App);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT occurrence.scheduled_utc_ticks, occurrence.invocation_id,
                   retry.max_attempts, retry.delay_ticks, retry.retry_effects
            FROM actor_schedule_occurrences AS occurrence
            JOIN actor_invocation_retry_policies AS retry USING (application_id, invocation_id)
            WHERE occurrence.revision = $revision ORDER BY occurrence.scheduled_utc_ticks
            """;
        command.Parameters.AddWithValue("$revision", id);
        var invocations = new List<string>();
        using (var reader = command.ExecuteReader())
        {
            foreach (var instant in expected)
            {
                Assert.True(reader.Read());
                Assert.Equal(instant.UtcTicks, reader.GetInt64(0));
                Assert.Equal((revision.Retry.MaxAttempts, revision.Retry.Delay.Ticks, revision.Retry.RetryEffects),
                    (reader.GetInt32(2), reader.GetInt64(3), reader.GetBoolean(4)));
                invocations.Add(reader.GetString(1));
            }
            Assert.False(reader.Read());
        }
        var route = MakeRoute(revision);
        var contract = (ReadOnlyMemory<byte>)route.GetType().GetProperty("ContractMetadata", Members)!.GetValue(route)!;
        foreach (var invocation in invocations)
        {
            var work = Assert.IsType<ActorSqlitePinnedWork>(ActorSqlitePinnedWorkReader.Read(connection, null, App, invocation));
            Assert.Equal((revision.Target, revision.Actor, "dispatch"), (work.RequestedActorId, work.SelectedActorId, work.Operation));
            Assert.Equal(contract.ToArray(), work.Contract);
            Assert.Equal("{\"amount\":" + revision.Payload.ToString(CultureInfo.InvariantCulture) + "}",
                System.Text.Encoding.UTF8.GetString(work.Payload));
        }
    }

    private static ActorSqliteScheduleStore.BoundRecovery Complete(ActorSqliteScheduleStore.BoundRecovery scan)
    {
        while (!scan.Advance(2)) { }
        return scan;
    }

    private sealed record Revision(string Name, string Id, string Target, string Actor, int Payload,
        ActorSqliteRetryPolicy Retry, DateTimeOffset Activation);

    private static async Task<ReadyHost> Start(StoreFile file, Revision revision)
    {
        var provider = new Provider();
        var intake = new ActorSqliteTargetedIntake(file.Path, App, TimeSpan.FromDays(1),
            retryPolicies: new Dictionary<string, ActorSqliteRetryPolicy> { [revision.Target] = revision.Retry });
        var declaration = New(Core("CheckedHostDeclaration`3", typeof(IProvider), typeof(Message), typeof(int)),
            Route, "Provider", provider, false,
            (Func<IProvider, object?, object>)((_, _) => throw new InvalidOperationException("Handoff created an actor.")),
            (Func<object, Message, Task<int>>)((_, _) => throw new InvalidOperationException("Handoff invoked an actor.")));
        declaration.GetType().GetProperty("DefaultActorType", Members)!.SetValue(declaration, typeof(Actor));
        var descriptor = Core("CheckedHostCronDescriptor");
        declaration.GetType().GetProperty("CronDescriptors", Members)!.SetValue(declaration,
            ArrayOf(descriptor, New(descriptor, Name, typeof(Actor), typeof(Message), "* * * * *")));
        var checkedRoute = New(Core("CheckedTargetedRoute`2", typeof(Message), typeof(int)), MakeRoute(revision), null);
        var dispatcher = New(Core("CheckedTargetedDispatcher"), App, intake, ArrayOf(Core("CheckedTargetedRoute"), checkedRoute));
        var policy = Core("ScheduleRecoveryPolicy").GetProperty("RunOnce", Members)!.GetValue(null);
        var declarationType = Core("CheckedHostSchedule");
        var schedule = New(declarationType, revision.Name, revision.Id, Route, revision.Target, typeof(Actor), Name,
            new Message(revision.Payload), revision.Activation, policy);
        var set = New(Core("CheckedHostScheduleSet"), App, intake, ArrayOf(declarationType, schedule));
        var host = New(Core("CheckedApplicationHost`1", typeof(IProvider)));
        var start = host.GetType().GetMethod("StartRoutesWithSchedulesAsync", Members)!.MakeGenericMethod(typeof(Provider));
        var parameters = start.GetParameters();
        var routes = ArrayOf(Core("CheckedHostRegistration`1", typeof(IProvider)), declaration);
        var opened = New(Core("OpenedHostProvider`1", typeof(IProvider)), provider, (Func<ValueTask>)(() => ValueTask.CompletedTask));
        var ready = (Task)Call(start, host, provider, ConstantDelegate(parameters[1].ParameterType, routes),
            Settings(), "default", Array.Empty<KeyValuePair<string, string>>(),
            ConstantDelegate(parameters[5].ParameterType, New(parameters[5].ParameterType.GetMethod("Invoke")!.ReturnType, opened)),
            set, CancellationToken.None, dispatcher)!;
        await ready;
        Assert.Null(ready.GetType().GetProperty("Result")!.GetValue(ready));
        return new(host, intake, revision);
    }

    private static object MakeRoute(Revision revision)
    {
        var scalar = Core("TargetedJsonContract`1", typeof(int)).GetMethod("Scalar", Members)!;
        var inputRecord = Core("TargetedJsonContract`1", typeof(Message)).GetMethod("InputRecord", Members)!;
        var materializer = inputRecord.GetParameters()[3].ParameterType;
        var record = Expression.Parameter(materializer.GetMethod("Invoke")!.GetParameters()[0].ParameterType);
        var amount = Expression.Convert(Expression.Call(record, record.Type.GetMethod("ValueAt", Members)!,
            Expression.Constant(0)), typeof(int));
        var materialize = Expression.Lambda(materializer,
            Expression.New(typeof(Message).GetConstructor([typeof(int)])!, amount), record).Compile();
        var field = Core("JsonRecordField");
        var schema = New(Core("JsonScalarRecordSchema"), ArrayOf(field,
            New(field, "amount", Enum.Parse(Core("JsonRecordFieldKind"), "Integer"), false, null, null)));
        var input = Call(inputRecord, null, revision.Id + "-input", schema,
            (Func<Message, object?[]>)(value => [value.Amount]), materialize);
        return New(Core("TargetedIntakeRoute`2", typeof(Message), typeof(int)), Route, revision.Target, revision.Actor,
            input, Call(scalar, null, revision.Id + "-result", false));
    }

    private sealed record ReadyHost(object Host, ActorSqliteTargetedIntake Intake, Revision Revision) : IAsyncDisposable
    {
        internal void Initialize() => Call(IntakeMethod("InitializeSchedule"), Intake, Host, Revision.Name, CancellationToken.None);

        internal ActorSqliteScheduleStore.BoundRecovery Begin(DateTimeOffset cutoff) =>
            Assert.IsType<ActorSqliteScheduleStore.BoundRecovery>(
                Call(IntakeMethod("BeginScheduleRecovery"), Intake, Host, Revision.Name, cutoff, CancellationToken.None));

        internal bool Activate(ActorSqliteScheduleStore.BoundRecovery scan, ActorSqliteTargetedIntake? intake = null) =>
            Assert.IsType<bool>(Call(IntakeMethod("ActivateScheduleRevision"), intake ?? Intake,
                scan, Host, Revision.Name, CancellationToken.None));

        internal bool ActivateAt(ActorSqliteScheduleStore store, ActorSqliteScheduleStore.BoundRecovery scan,
            CancellationToken cancellationToken)
        {
            var frozen = Call(Host.GetType().GetMethod("GetSchedule", Members)!, Host, Revision.Name, Intake);
            return Assert.IsType<bool>(Call(scan.GetType().GetMethod("Activate", Members)!, scan,
                store, frozen, Revision.Retry, cancellationToken));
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
        var profiles = ArrayOf(profile, New(profile, "default", null));
        var bindings = ArrayOf(parameters[2].ParameterType.GetGenericArguments().Single());
        var schema = New(Core("JsonScalarRecordSchema"), ArrayOf(Core("JsonRecordField")));
        var settings = Expression.New(constructor, Expression.Constant(schema),
            Expression.Convert(Expression.Constant(profiles), parameters[1].ParameterType),
            Expression.Convert(Expression.Constant(bindings), parameters[2].ParameterType),
            Expression.Default(parameters[3].ParameterType),
            Expression.Convert(Expression.Constant((ReadOnlyMemory<byte>)"{}"u8.ToArray()), parameters[4].ParameterType),
            Expression.Default(parameters[5].ParameterType));
        return Expression.Lambda<Func<object>>(settings).Compile()();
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

    private static Array ArrayOf(Type type, params object[] values)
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

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo? owned;

        internal StoreFile(string? directory = null)
        {
            if (directory is null)
                owned = System.IO.Directory.CreateTempSubdirectory("dsharp-bound-revision-");
            Directory = directory ?? owned!.FullName;
            if (owned is not null) ActorSqliteDatabase.OpenAndBind(Path, App).Dispose();
        }

        internal string Directory { get; }
        internal string Path => System.IO.Path.Combine(Directory, "actors.db");
        internal ActorSqliteScheduleStore Store => new(Path, App);
        internal int Count(string table) => checked((int)Assert.IsType<long>(Query($"SELECT count(*) FROM {table}")));

        internal object? Query(string sql)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar();
        }

        public void Dispose() => owned?.Delete(recursive: true);
    }
}
