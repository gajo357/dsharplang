using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteObservedScheduleDeactivationTests
{
    private const string App = "observed-schedule-deactivation";
    private const string Target = "orders";
    private const string Implementation = "orders.default";
    private const string Name = "nightly";
    private const string RouteKey = "Demo.Orders";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly DateTimeOffset Activation = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Cutoff = Activation.AddMinutes(3);

    [Fact]
    public async Task RetiresAtTheObservedClockBoundaryAndLeavesCommittedInvocations()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        Occurrence[] committed;
        var retirement = At(7).AddTicks(2);
        await using (var host = await Start(file, clock))
        {
            host.Initialize();
            var driver = host.Driver();
            Assert.Throws<InvalidOperationException>(() => driver.Deactivate());
            Assert.Equal(0, clock.Reads);
            driver.BeginObservation();
            Drain(driver);
            committed = file.Occurrences();
            Assert.Single(committed);

            var stale = host.Recovery(At(8));
            while (!stale.Advance(1)) { }
            clock.Now = At(8);
            Assert.Equal(ScheduleStepOutcome.Continue, driver.Step(1));
            clock.Now = Cutoff.AddTicks(-1);
            var reads = clock.Reads;
            Assert.False(driver.Deactivate());
            Assert.Equal(reads + 1, clock.Reads);
            Assert.Equal((Cutoff, 2L), file.Progress());
            Assert.Equal(committed, file.Occurrences());

            clock.Now = retirement.ToOffset(TimeSpan.FromHours(2));
            Assert.True(driver.Deactivate());
            Assert.Equal(reads + 2, clock.Reads);
            Assert.Equal(ScheduleStepOutcome.Inactive, driver.Step(100));
            Assert.Equal(reads + 2, clock.Reads);
            Assert.False(stale.Commit());
        }

        await using var reopened = await Start(file, clock);
        Assert.Null(file.Store.Read(Name));
        Assert.Equal(retirement.UtcTicks, file.Query("SELECT finalized_utc_ticks FROM actor_schedule_retired_revisions"));
        Assert.Equal(2L, file.Query("SELECT discarded_count FROM actor_schedule_retired_revisions"));
        Assert.Equal(0, file.Count("actor_schedule_bindings"));
        Assert.Equal(committed, file.Occurrences());
        AssertQueueMatches(file);
        var next = reopened.Driver();
        next.BeginObservation();
        Assert.Throws<InvalidOperationException>(() => next.Step(100));
        Assert.Equal(ScheduleStepOutcome.Inactive, next.Step(100));
    }

    [Fact]
    public async Task CancelledAndFailedRemovalPreserveAnObservedReplacementBoundary()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        await using var host = await Start(file, clock);
        host.Initialize();
        var driver = host.Driver();
        driver.BeginObservation();
        Drain(driver);
        clock.Now = At(5);
        Assert.Equal(At(5), driver.BeginReplacement());
        Drain(driver);
        var committed = file.Occurrences();

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var reads = clock.Reads;
        Assert.Throws<OperationCanceledException>(() => driver.Deactivate(cancellation.Token));
        Assert.Equal(reads, clock.Reads);
        file.Query("""
            CREATE TRIGGER refuse_retirement BEFORE DELETE ON actor_schedule_state
            BEGIN SELECT RAISE(ABORT, 'retirement refused'); END;
            """);
        clock.Now = At(8);
        Assert.Contains("retirement refused", Assert.Throws<SqliteException>(() => driver.Deactivate()).Message);
        Assert.Equal((At(5), 2L), file.Progress());
        Assert.Equal(1, file.Count("actor_schedule_bindings"));
        Assert.Equal(0, file.Count("actor_schedule_retired_revisions"));
        Assert.Equal(committed, file.Occurrences());

        file.Query("DROP TRIGGER refuse_retirement");
        Drain(driver);
        Assert.Equal(At(5), driver.BeginReplacement());
        Assert.Equal(reads + 1, clock.Reads);
        Assert.True(driver.Deactivate());
        Assert.Equal(ScheduleStepOutcome.Inactive, driver.Step(100));
        Assert.Equal(committed, file.Occurrences());
        AssertQueueMatches(file);
    }

    [Fact]
    public async Task ReconcilesRemovalAfterLosingTheCommitAcknowledgement()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        var loseResponse = false;
        await using var host = await Start(file, clock, afterCommit: () =>
        {
            if (loseResponse) throw new IOException("Lost removal acknowledgement.");
        });
        host.Initialize();
        var driver = host.Driver();
        driver.BeginObservation();
        Drain(driver);
        clock.Now = At(5);
        Assert.Equal(At(5), driver.BeginReplacement());
        Drain(driver);
        var committed = file.Occurrences();

        loseResponse = true;
        clock.Now = At(8);
        Assert.Throws<IOException>(() => driver.Deactivate());
        Assert.Null(file.Store.Read(Name));
        Assert.Equal(At(8).UtcTicks, file.Query("SELECT finalized_utc_ticks FROM actor_schedule_retired_revisions"));
        Assert.Equal(1, file.Count("actor_schedule_retired_revisions"));
        Assert.Equal(0, file.Count("actor_schedule_bindings"));

        Assert.Throws<InvalidOperationException>(() => driver.Step(100));
        Assert.Equal(ScheduleStepOutcome.Inactive, driver.Step(100));
        Assert.Equal(committed, file.Occurrences());
        AssertQueueMatches(file);
    }

    private static DateTimeOffset At(int minutes) => Activation.AddMinutes(minutes);

    private static void Drain(ActorSqliteScheduleDriver driver)
    {
        for (var step = 0; step < 100; step++)
        {
            var outcome = driver.Step(1);
            if (outcome == ScheduleStepOutcome.IntervalComplete) return;
            Assert.Equal(ScheduleStepOutcome.Continue, outcome);
        }

        Assert.Fail("The interval did not finish within 100 steps.");
    }

    private static void AssertQueueMatches(StoreFile file)
    {
        var rows = file.Occurrences();
        Assert.Equal(rows.Length, file.Count("actor_invocations"));
        Assert.Equal(rows.Length, file.Count("actor_submissions"));
        foreach (var row in rows)
        {
            var work = Assert.IsType<ActorSqlitePinnedWork>(ActorSqlitePinnedWorkReader.Read(file.Path, App, row.Invocation));
            Assert.Equal((Target, Implementation, "dispatch"), (work.RequestedActorId, work.SelectedActorId, work.Operation));
            Assert.Equal("""{"amount":42}"""u8.ToArray(), work.Payload);
        }
    }

    // These tests use the real checked host despite the runtime types being internal.
    private static async Task<ReadyHost> Start(StoreFile file, Clock clock, Action? afterCommit = null)
    {
        var provider = new Provider();
        var intake = new ActorSqliteTargetedIntake(file.Path, App, TimeSpan.FromDays(1), clock, afterCommit);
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
        var schedule = New(type, Name, "r1", RouteKey, Target, typeof(Actor), Name, new Message(42),
            Activation, Core("ScheduleRecoveryPolicy").GetProperty("RunOnce", Members)!.GetValue(null)!);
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
        return new(host, intake);
    }

    private sealed record ReadyHost(object Host, ActorSqliteTargetedIntake Intake) : IAsyncDisposable
    {
        internal void Initialize() => Call(IntakeMethod("InitializeSchedule"), Intake, Host, Name, CancellationToken.None);

        internal ActorSqliteScheduleDriver Driver() =>
            Assert.IsType<ActorSqliteScheduleDriver>(Call(IntakeMethod("CreateScheduleDriver"), Intake, Host, Name, 2));

        internal ActorSqliteScheduleStore.BoundRecovery Recovery(DateTimeOffset cutoff) =>
            Assert.IsType<ActorSqliteScheduleStore.BoundRecovery>(Call(IntakeMethod("BeginScheduleRecovery"),
                Intake, Host, Name, cutoff, CancellationToken.None));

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
        internal int Reads { get; private set; }

        public override DateTimeOffset GetUtcNow()
        {
            Reads++;
            return Now;
        }
    }

    private sealed record Occurrence(string App, string Name, string Revision, long Ticks, string Invocation);

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo directory = System.IO.Directory.CreateTempSubdirectory("dsharp-schedule-deactivation-");

        internal StoreFile() => ActorSqliteDatabase.OpenAndBind(Path, App).Dispose();

        internal string Path => System.IO.Path.Combine(directory.FullName, "actors.db");
        internal ActorSqliteScheduleStore Store => new(Path, App);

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

        public void Dispose() => directory.Delete(recursive: true);
    }
}
