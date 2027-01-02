using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteScheduleWakeTests
{
    private const string App = "checked-schedule-wake";
    private const string Target = "orders";
    private const string Implementation = "orders.default";
    private const string Name = "nightly";
    private const string RouteKey = "Demo.Orders";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly DateTimeOffset Activation = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Cutoff = Activation.AddMinutes(3);

    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task RecoversWithoutAWakeAndCoalescesLiveTurnsWithContinuation()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        Action? onCommit = null;
        await using var host = await Start(file, clock, "Skip", () => onCommit?.Invoke());
        host.Initialize();
        var wake = host.Wake(100);
        var source = new ManualWake();

        Assert.Equal(0, clock.Reads);
        var observation = wake.BeginObservation(source.Register);
        Assert.True(await observation.WaitForTurnAsync().AsTask().WaitAsync(Deadline));
        Assert.Equal(ScheduleStepOutcome.IntervalComplete, wake.TryRunTurn(observation));
        Assert.Equal((Cutoff, 3L), file.Progress());
        Assert.Null(wake.TryRunTurn(observation));
        Assert.Equal(1, clock.Reads);

        clock.Now = At(8);
        source.Raise();
        source.Raise();
        Assert.Equal(1, clock.Reads);
        Assert.Equal((Cutoff, 3L), file.Progress());
        Assert.Equal(ScheduleStepOutcome.Continue, wake.TryRunTurn(observation));
        Assert.Equal((At(5), 3L), file.Progress());
        source.Raise(); // A pending continuation already owns this turn.
        Assert.Equal(ScheduleStepOutcome.Continue, wake.TryRunTurn(observation));
        Assert.Equal((At(7), 3L), file.Progress());
        Assert.Equal(2, clock.Reads);

        onCommit = source.Raise;
        Assert.Equal(ScheduleStepOutcome.IntervalComplete, wake.TryRunTurn(observation));
        Assert.Equal((At(8), 3L), file.Progress());
        Assert.Equal(2, clock.Reads);
        onCommit = null;
        clock.Now = At(9);
        Assert.Equal(ScheduleStepOutcome.IntervalComplete, wake.TryRunTurn(observation));
        Assert.Null(wake.TryRunTurn(observation));
        Assert.Equal(3, clock.Reads);
        Assert.Equal(Enumerable.Range(4, 6).Select(minute => At(minute).UtcTicks),
            file.Occurrences().Select(row => row.Ticks));
        AssertQueueMatches(file);
        wake.EndObservation(observation);
        Assert.True(source.Released);
    }

    [Fact]
    public async Task RevocationFencesRetainedCallbacksWhileAnAdmittedCommitSettles()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var block = false;
        await using var host = await Start(file, clock, "Skip", () =>
        {
            if (!block) return;
            entered.SetResult();
            Assert.True(release.Wait(Deadline));
        });
        host.Initialize();
        var wake = host.Wake(100);
        var source = new ManualWake(signalDuringRegistration: true);
        var first = wake.BeginObservation(source.Register);
        Assert.Equal(ScheduleStepOutcome.IntervalComplete, wake.TryRunTurn(first));

        clock.Now = At(8);
        block = true;
        source.Raise();
        var admitted = Task.Run(() => wake.TryRunTurn(first));
        await entered.Task.WaitAsync(Deadline);
        var revoked = Task.Run(() => wake.EndObservation(first));
        try
        {
            Assert.False(await first.WaitForTurnAsync().AsTask().WaitAsync(Deadline));
            Assert.False(revoked.IsCompleted);
            source.Raise();
        }
        finally
        {
            release.Set();
            await revoked.WaitAsync(Deadline);
        }
        Assert.Equal(ScheduleStepOutcome.Continue, await admitted.WaitAsync(Deadline));
        Assert.True(source.Released);
        Assert.Null(wake.TryRunTurn(first));
        Assert.Equal((At(5), 3L), file.Progress());
        var committed = file.Occurrences();
        Assert.Equal(2, committed.Length);

        block = false;
        clock.Now = At(8);
        await using var reopened = await Start(file, clock, "Skip");
        var resumedWake = reopened.Wake(100);
        var second = resumedWake.BeginObservation(new ManualWake().Register);
        source.Raise();
        Assert.Null(resumedWake.TryRunTurn(first));
        Assert.Equal(ScheduleStepOutcome.IntervalComplete, resumedWake.TryRunTurn(second));
        source.Raise();
        Assert.Null(resumedWake.TryRunTurn(second));
        Assert.Equal((At(8), 6L), file.Progress());
        Assert.Equal(committed, file.Occurrences());
        AssertQueueMatches(file);
        resumedWake.EndObservation(second);

        // Reuse the original adapter with a new observation identity as well.
        var third = wake.BeginObservation(new ManualWake().Register);
        source.Raise();
        Assert.Null(wake.TryRunTurn(first));
        Assert.Equal(ScheduleStepOutcome.IntervalComplete, wake.TryRunTurn(third));
        source.Raise();
        Assert.Null(wake.TryRunTurn(third));
        wake.EndObservation(third);
    }

    [Fact]
    public async Task StaleScanWaitsForExplicitRearmAndUsesOriginalRecoveryCutoff()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        await using var host = await Start(file, clock, "Skip");
        host.Initialize();
        var source = new ManualWake();
        var wake = host.Wake(1);
        var observation = wake.BeginObservation(source.Register);
        Assert.Equal(ScheduleStepOutcome.Continue, wake.TryRunTurn(observation));
        var competing = host.Recovery(At(2));
        while (!competing.Advance(1)) { }
        Assert.True(competing.Commit());
        Assert.Equal(ScheduleStepOutcome.Retry, Drain(wake, observation));
        source.Raise();
        Assert.Null(wake.TryRunTurn(observation));
        Assert.Equal((At(2), 2L), file.Progress());

        clock.Now = At(8);
        Assert.True(wake.Rearm(observation));
        Assert.False(wake.Rearm(observation));
        Assert.Equal(ScheduleStepOutcome.IntervalComplete, Drain(wake, observation));
        Assert.Equal((Cutoff, 3L), file.Progress());
        Assert.Equal(1, clock.Reads);
        wake.EndObservation(observation);
    }

    [Fact]
    public async Task FailedCommitAcknowledgementDoesNotAutomaticallyRetryOrDuplicateWork()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        var source = new ManualWake();
        var fail = false;
        await using var host = await Start(file, clock, "Skip", () =>
        {
            if (!fail) return;
            source.Raise();
            throw new IOException("Lost commit acknowledgement.");
        });
        host.Initialize();
        var wake = host.Wake(100);
        var observation = wake.BeginObservation(source.Register);
        Assert.Equal(ScheduleStepOutcome.IntervalComplete, wake.TryRunTurn(observation));

        fail = true;
        clock.Now = At(8);
        source.Raise();
        Assert.Throws<IOException>(() => wake.TryRunTurn(observation));
        Assert.Equal((At(5), 3L), file.Progress());
        var committed = file.Occurrences();
        Assert.Equal(2, committed.Length);
        source.Raise();
        Assert.Null(wake.TryRunTurn(observation));

        fail = false;
        clock.Now = At(10);
        Assert.True(wake.Rearm(observation));
        Assert.Equal(ScheduleStepOutcome.IntervalComplete, Drain(wake, observation));
        Assert.Equal((At(8), 3L), file.Progress());
        Assert.Equal(2, clock.Reads);
        Assert.Equal(committed, file.Occurrences().Take(committed.Length));
        AssertQueueMatches(file);
        wake.EndObservation(observation);
    }

    [Fact]
    public async Task FailedRegistrationAndAStoppedHostLeaveNoAdmittedTurns()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        await using var host = await Start(file, clock, "Skip");
        host.Initialize();
        Assert.Throws<ArgumentOutOfRangeException>(() => host.Wake(0));
        var wake = host.Wake(100);
        Action? stale = null;
        Assert.Throws<IOException>(() => wake.BeginObservation(callback =>
        {
            stale = callback;
            callback();
            Assert.Equal((Activation, 0L), file.Progress());
            throw new IOException("Wake registration failed.");
        }));

        clock.Now = At(5);
        var source = new ManualWake();
        var observation = wake.BeginObservation(source.Register);
        stale!();
        Assert.Equal(ScheduleStepOutcome.IntervalComplete, wake.TryRunTurn(observation));
        Assert.Null(wake.TryRunTurn(observation));
        Assert.Equal((At(5), 5L), file.Progress());

        source.Raise();
        await host.DisposeAsync();
        Assert.Throws<InvalidOperationException>(() => wake.TryRunTurn(observation));
        source.Raise();
        Assert.False(await observation.WaitForTurnAsync().AsTask().WaitAsync(Deadline));
        Assert.False(wake.Rearm(observation));
        Assert.Null(wake.TryRunTurn(observation));
        Assert.Equal((At(5), 5L), file.Progress());
        wake.EndObservation(observation);
        Assert.True(source.Released);
    }

    private static ScheduleStepOutcome Drain(ActorSqliteScheduleWake wake, ActorSqliteScheduleWake.Observation observation)
    {
        for (var step = 0; step < 100; step++)
        {
            var outcome = wake.TryRunTurn(observation);
            Assert.NotNull(outcome);
            if (outcome != ScheduleStepOutcome.Continue) return outcome.Value;
        }

        throw new InvalidOperationException("The interval did not finish within 100 turns.");
    }

    private sealed class ManualWake(bool signalDuringRegistration = false)
    {
        private Action? onWake;
        internal bool Released { get; private set; }

        internal IDisposable Register(Action callback)
        {
            onWake = callback;
            if (signalDuringRegistration) callback();
            return new Registration(this);
        }

        // Retains the callback even after release, like a source with a late queued wake.
        internal void Raise() => onWake?.Invoke();

        private sealed class Registration(ManualWake source) : IDisposable
        {
            public void Dispose() => source.Released = true;
        }
    }

    private static DateTimeOffset At(int minutes) => Activation.AddMinutes(minutes);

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

        internal ActorSqliteScheduleWake Wake(int budget) =>
            Assert.IsType<ActorSqliteScheduleWake>(Call(IntakeMethod("CreateScheduleWake"), Intake, Host, Name, 2, budget));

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
        private readonly DirectoryInfo directory = System.IO.Directory.CreateTempSubdirectory("dsharp-schedule-wake-");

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
