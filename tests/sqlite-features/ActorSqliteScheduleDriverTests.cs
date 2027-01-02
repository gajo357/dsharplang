using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteScheduleDriverTests
{
    private const string App = "checked-schedule-driver";
    private const string Target = "orders";
    private const string Implementation = "orders.default";
    private const string Name = "nightly";
    private const string RouteKey = "Demo.Orders";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly DateTimeOffset Activation = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Cutoff = Activation.AddMinutes(3);

    [Theory]
    [InlineData("Skip", 0, 3)]
    [InlineData("RunOnce", 1, 2)]
    [InlineData("CatchUp", 2, 1)]
    public async Task KeepsFixedCutoffsAcrossBoundedRecoveryAndLiveSteps(string policy, int retained, long discarded)
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        await using var host = await Start(file, clock, policy);
        host.Initialize();
        var driver = host.Driver();
        Assert.Equal(ScheduleStepOutcome.Inactive, driver.Step(1));
        Assert.Equal(0, clock.Reads);
        driver.BeginObservation();
        Assert.Throws<InvalidOperationException>(driver.BeginObservation);
        Assert.Equal(ScheduleStepOutcome.Continue, driver.Step(1));
        Assert.Equal((Activation, 0L), file.Progress());

        clock.Now = At(8);
        Drain(driver);
        Assert.Equal((Cutoff, discarded), file.Progress());
        Assert.Equal(retained, file.Occurrences().Length);
        Assert.Equal(1, clock.Reads);

        Assert.Equal(ScheduleStepOutcome.Continue, driver.Step(1));
        Assert.Equal((Cutoff, discarded), file.Progress());
        clock.Now = At(10);
        for (var step = 0; step < 100 && file.Progress().Progress < At(5); step++)
            Assert.Equal(ScheduleStepOutcome.Continue, driver.Step(1));

        Assert.Equal((At(5), discarded), file.Progress());
        Assert.Equal(retained + 2, file.Occurrences().Length);
        Drain(driver);
        Assert.Equal((At(8), discarded), file.Progress());
        Assert.Equal(2, clock.Reads);
        var expected = Enumerable.Range(4 - retained, retained + 5).Select(minute => At(minute).UtcTicks);
        Assert.Equal(expected, file.Occurrences().Select(row => row.Ticks));
        AssertQueueMatches(file);

        Drain(driver);
        Assert.Equal((At(10), discarded), file.Progress());
        Assert.Equal(3, clock.Reads);
    }

    [Fact]
    public async Task LossDropsAnUncommittedLiveIntervalAndRestartRecoversFromPersistedProgress()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        Occurrence[] committed;
        await using (var host = await Start(file, clock, "Skip"))
        {
            host.Initialize();
            var driver = host.Driver();
            driver.BeginObservation();
            Drain(driver);
            clock.Now = At(6);
            Assert.Equal(ScheduleStepOutcome.Continue, driver.Step(100));
            Assert.Equal((At(5), 3L), file.Progress());
            committed = file.Occurrences();
            driver.EndObservation();
            clock.Now = At(8);
            Assert.Equal(ScheduleStepOutcome.Inactive, driver.Step(100));
            Assert.Equal(committed, file.Occurrences());
        }

        await using var reopened = await Start(file, clock, "Skip");
        var next = reopened.Driver();
        next.BeginObservation();
        Drain(next);
        Assert.Equal((At(8), 6L), file.Progress());
        Assert.Equal(committed, file.Occurrences());

        next.EndObservation();
        clock.Now = At(4);
        next.BeginObservation();
        Drain(next);
        Drain(next);
        Assert.Equal((At(8), 6L), file.Progress());
        Assert.Equal(committed, file.Occurrences());

        clock.Now = At(9).AddTicks(7);
        Drain(next);
        Assert.Equal((clock.Now, 6L), file.Progress());
        Assert.Equal(committed.Append(file.Occurrences()[^1]), file.Occurrences());
        Assert.Equal(At(9).UtcTicks, file.Occurrences()[^1].Ticks);
        AssertQueueMatches(file);
    }

    [Fact]
    public async Task StaleAndCancelledScansResumeWithTheOriginalCutoff()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        await using var host = await Start(file, clock);
        host.Initialize();
        var driver = host.Driver();
        driver.BeginObservation();
        Assert.Equal(ScheduleStepOutcome.Continue, driver.Step(1));

        var other = host.Recovery(At(2));
        while (!other.Advance(1)) { }
        Assert.True(other.Commit());
        Assert.Equal(ScheduleStepOutcome.Retry, driver.Step(100));
        clock.Now = At(8);
        Drain(driver);
        Assert.Equal((Cutoff, 1L), file.Progress());

        Assert.Equal(ScheduleStepOutcome.Continue, driver.Step(1));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => driver.Step(100, cancellation.Token));
        Assert.Equal((Cutoff, 1L), file.Progress());
        clock.Now = At(10);
        Drain(driver);
        Assert.Equal((At(8), 1L), file.Progress());
        Assert.Equal(2, clock.Reads);
        Assert.Equal(Enumerable.Range(2, 7).Select(minute => At(minute).UtcTicks),
            file.Occurrences().Select(row => row.Ticks));
        AssertQueueMatches(file);
    }

    [Fact]
    public async Task FailedAndUnacknowledgedWritesRetryWithoutDuplicatingCommittedInvocations()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        var loseResponse = false;
        await using var host = await Start(file, clock, afterCommit: () =>
        {
            if (!loseResponse) return;
            loseResponse = false;
            throw new IOException("Lost commit acknowledgement.");
        });
        host.Initialize();
        var driver = host.Driver();
        driver.BeginObservation();
        Drain(driver);

        clock.Now = At(8);
        file.Query("""
            CREATE TRIGGER fail_batch BEFORE INSERT ON actor_schedule_occurrences
            WHEN NEW.scheduled_utc_ticks > (SELECT max(scheduled_utc_ticks) FROM actor_schedule_occurrences)
            BEGIN SELECT RAISE(ABORT, 'schedule batch failed'); END;
            """);
        Assert.Contains("schedule batch failed", Assert.Throws<SqliteException>(() => driver.Step(100)).Message);
        Assert.Equal((Cutoff, 2L), file.Progress());
        Assert.Single(file.Occurrences());
        file.Query("DROP TRIGGER fail_batch");

        loseResponse = true;
        clock.Now = At(10);
        Assert.Throws<IOException>(() => driver.Step(100));
        Assert.Equal((At(5), 2L), file.Progress());
        var committed = file.Occurrences();
        Assert.Equal(3, committed.Length);
        Drain(driver);
        Assert.Equal((At(8), 2L), file.Progress());
        Assert.Equal(2, clock.Reads);
        Assert.Equal(committed, file.Occurrences().Take(committed.Length));
        Assert.Equal(Enumerable.Range(3, 6).Select(minute => At(minute).UtcTicks),
            file.Occurrences().Select(row => row.Ticks));
        AssertQueueMatches(file);
    }

    [Fact]
    public async Task ChangedBindingAndStoppedHostEndObservation()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        await using var host = await Start(file, clock);
        var driver = host.Driver();
        driver.BeginObservation();
        Assert.EndsWith("missing stored definition.", Assert.Throws<InvalidOperationException>(() => driver.Step(100)).Message);
        Assert.Equal(ScheduleStepOutcome.Inactive, driver.Step(100));

        host.Initialize();
        driver.BeginObservation();
        Drain(driver);
        clock.Now = At(8);
        Assert.Equal(ScheduleStepOutcome.Continue, driver.Step(1));
        file.Query("""UPDATE actor_schedule_bindings SET payload = CAST('{"amount":17}' AS BLOB)""");
        Assert.Equal(ScheduleStepOutcome.Retry, driver.Step(100));
        Assert.EndsWith("payload.", Assert.Throws<InvalidOperationException>(() => driver.Step(100)).Message);
        Assert.Equal(ScheduleStepOutcome.Inactive, driver.Step(100));
        file.Query("""UPDATE actor_schedule_bindings SET payload = CAST('{"amount":42}' AS BLOB)""");

        driver.BeginObservation();
        Assert.Equal(ScheduleStepOutcome.Continue, driver.Step(1));
        await host.DisposeAsync();
        Assert.Throws<InvalidOperationException>(() => driver.Step(100));
        Assert.Equal(ScheduleStepOutcome.Inactive, driver.Step(100));
        Assert.Equal((Cutoff, 2L), file.Progress());
        Assert.Single(file.Occurrences());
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
    private static async Task<ReadyHost> Start(StoreFile file, Clock clock, string policy = "RunOnce",
        Action? afterCommit = null)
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
        var schedule = New(type, Name, "r1", RouteKey, Target, typeof(Actor), Name, new Message(42), Activation, Policy(policy));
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
        private readonly DirectoryInfo directory = System.IO.Directory.CreateTempSubdirectory("dsharp-schedule-driver-");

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
