using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteScheduleWakeHandoffTests
{
    private const string App = "wake-schedule-handoff";
    private const string Target = "orders";
    private const string Implementation = "orders.default";
    private const string Name = "nightly";
    private const string RouteKey = "Demo.Orders";
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly DateTimeOffset Activation = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Cutoff = Activation.AddMinutes(3);

    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task DrainsTheFixedBoundaryAndFencesTheOldWakeAfterActivation()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var block = false;
        await using (var old = await Start(file, clock, "Skip", () =>
        {
            if (!block) return;
            entered.TrySetResult();
            Assert.True(release.Wait(Deadline));
        }))
        {
            old.Initialize();
            var wake = old.Wake();
            var source = new ManualWake();
            var observation = wake.BeginObservation(source.Register);
            Assert.Equal(ScheduleStepOutcome.IntervalComplete, wake.TryRunTurn(observation));
            block = true;
            clock.Now = At(6);
            source.Raise();
            var admitted = Task.Run(() => wake.TryRunTurn(observation));
            var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Task<DateTimeOffset?>? replacementRequest = null;
            try
            {
                await entered.Task.WaitAsync(Deadline);
                clock.Now = At(8);
                replacementRequest = Task.Run(() =>
                {
                    requested.SetResult();
                    return wake.TryBeginReplacement(observation);
                });
                await requested.Task.WaitAsync(Deadline);
                Assert.False(replacementRequest.IsCompleted);
            }
            finally
            {
                block = false;
                release.Set();
                await admitted.WaitAsync(Deadline);
                if (replacementRequest is not null) await replacementRequest.WaitAsync(Deadline);
            }

            Assert.Equal(ScheduleStepOutcome.Continue, await admitted);
            Assert.Equal(At(8), await replacementRequest!);
            Assert.Equal(At(5), file.Progress().Progress);
            await using var replacement = await Start(file, clock, intake: old.Intake, revision: "r2",
                activatedAt: At(8), amount: 17);
            Assert.False(replacement.Activate(wake, observation));
            clock.Now = At(12);
            var reads = clock.Reads;
            Assert.Equal(ScheduleStepOutcome.Continue, wake.TryRunTurn(observation));
            Assert.Equal(At(6), file.Progress().Progress);
            Assert.Equal(ScheduleStepOutcome.IntervalComplete, wake.TryRunTurn(observation));
            Assert.Equal(At(8), file.Progress().Progress);
            Assert.Equal(reads, clock.Reads);

            source.Raise();
            Assert.True(await observation.WaitForTurnAsync().AsTask().WaitAsync(Deadline));
            Assert.True(replacement.Activate(wake, observation));
            Assert.Equal(1, source.Releases);
            source.Raise();
            Assert.False(await observation.WaitForTurnAsync().AsTask().WaitAsync(Deadline));
            Assert.Null(wake.TryRunTurn(observation));
            Assert.Null(wake.TryBeginReplacement(observation));
            Assert.False(replacement.Activate(wake, observation));
        }

        clock.Now = At(9);
        await using var reopened = await Start(file, clock, revision: "r2", activatedAt: At(8), amount: 17);
        var next = reopened.Wake();
        var nextSource = new ManualWake();
        var nextObservation = next.BeginObservation(nextSource.Register);
        Assert.Equal(ScheduleStepOutcome.IntervalComplete, next.TryRunTurn(nextObservation));
        next.EndObservation(nextObservation);
        var rows = file.Occurrences();
        Assert.Equal(Enumerable.Range(4, 6).Select(minute => At(minute).UtcTicks), rows.Select(row => row.Ticks));
        Assert.All(rows[..^1], row => Assert.Equal("r1", row.Revision));
        Assert.Equal("r2", rows[^1].Revision);
        AssertQueueMatches(file);
    }

    [Fact]
    public async Task ActivationFailurePausesWakesUntilRearmRechecksTheBinding()
    {
        using var file = new StoreFile();
        var clock = new Clock(Cutoff);
        var loseResponse = false;
        var source = new ManualWake();
        Occurrence[] committed;
        await using (var old = await Start(file, clock, "Skip", () =>
        {
            if (!loseResponse) return;
            source.Raise();
            throw new IOException("Lost activation acknowledgement.");
        }))
        {
            old.Initialize();
            var wake = old.Wake();
            var observation = wake.BeginObservation(source.Register);
            Assert.Equal(ScheduleStepOutcome.IntervalComplete, wake.TryRunTurn(observation));
            clock.Now = At(6);
            Assert.Equal(At(6), wake.TryBeginReplacement(observation));
            Assert.Equal(ScheduleStepOutcome.Continue, wake.TryRunTurn(observation));
            Assert.Equal(ScheduleStepOutcome.IntervalComplete, wake.TryRunTurn(observation));
            committed = file.Occurrences();
            Assert.Equal(3, committed.Length);

            await using var replacement = await Start(file, clock, intake: old.Intake, revision: "r2",
                activatedAt: At(6), amount: 17);
            file.Query("""
                CREATE TRIGGER refuse_handoff BEFORE INSERT ON actor_schedule_bindings WHEN NEW.revision = 'r2'
                BEGIN SELECT RAISE(ABORT, 'binding refused'); END;
                """);
            Assert.Contains("binding refused", Assert.Throws<SqliteException>(() => replacement.Activate(wake, observation)).Message);
            Assert.Equal("r1", file.Store.Read(Name)!.Definition.Revision);
            Assert.Equal(0, file.Count("actor_schedule_retired_revisions"));
            Assert.Equal(committed, file.Occurrences());
            source.Raise();
            Assert.Null(wake.TryRunTurn(observation));
            Assert.Equal(0, source.Releases);
            Assert.True(wake.Rearm(observation));
            Assert.Equal(ScheduleStepOutcome.IntervalComplete, wake.TryRunTurn(observation));

            file.Query("DROP TRIGGER refuse_handoff");
            loseResponse = true;
            Assert.Throws<IOException>(() => replacement.Activate(wake, observation));
            Assert.Equal("r2", file.Store.Read(Name)!.Definition.Revision);
            source.Raise();
            Assert.Null(wake.TryRunTurn(observation));
            Assert.True(wake.Rearm(observation));
            Assert.Throws<InvalidOperationException>(() => wake.TryRunTurn(observation));
            Assert.False(await observation.WaitForTurnAsync().AsTask().WaitAsync(Deadline));
            Assert.Equal(1, source.Releases);
            Assert.False(wake.Rearm(observation));
            Assert.False(replacement.Activate(wake, observation));
        }

        await using var reopened = await Start(file, clock, revision: "r2", activatedAt: At(6), amount: 17);
        Assert.Equal("r2", file.Store.Read(Name)!.Definition.Revision);
        Assert.Equal((At(6), 0L), file.Progress());
        Assert.Equal(1, file.Count("actor_schedule_retired_revisions"));
        Assert.Equal(committed, file.Occurrences());
        AssertQueueMatches(file);
    }

    private sealed class ManualWake
    {
        private Action? callback;
        internal int Releases { get; private set; }

        internal IDisposable Register(Action request)
        {
            callback = request;
            return new Registration(this);
        }

        internal void Raise() => callback?.Invoke();

        private sealed class Registration(ManualWake source) : IDisposable
        {
            public void Dispose() => source.Releases++;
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
            Assert.Equal(row.Revision == "r1" ? """{"amount":42}"""u8.ToArray() : """{"amount":17}"""u8.ToArray(), work.Payload);
        }
    }

    // These tests use the real checked host despite the runtime types being internal.
    private static async Task<ReadyHost> Start(StoreFile file, Clock clock, string policy = "RunOnce",
        Action? afterCommit = null, ActorSqliteTargetedIntake? intake = null, string revision = "r1",
        DateTimeOffset? activatedAt = null, int amount = 42)
    {
        var provider = new Provider();
        intake ??= new ActorSqliteTargetedIntake(file.Path, App, TimeSpan.FromDays(1), clock, afterCommit);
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
        var schedule = New(type, Name, revision, RouteKey, Target, typeof(Actor), Name, new Message(amount),
            activatedAt ?? Activation, Policy(policy));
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

        internal ActorSqliteScheduleWake Wake() =>
            Assert.IsType<ActorSqliteScheduleWake>(Call(IntakeMethod("CreateScheduleWake"), Intake, Host, Name, 2, 100));

        internal bool Activate(ActorSqliteScheduleWake previous, ActorSqliteScheduleWake.Observation observation) =>
            Assert.IsType<bool>(Call(IntakeMethod("ActivateWakingScheduleReplacement"), Intake, previous, observation,
                Host, Name, CancellationToken.None));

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
