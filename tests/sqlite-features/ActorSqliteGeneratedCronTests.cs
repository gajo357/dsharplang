using System.Linq.Expressions;
using System.Reflection;
using DSharp.GeneratedCronFixture;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;
using Reader = DSharp.GeneratedCronFixture.__DSharp_Interface_0;
using Request = DSharp.GeneratedCronFixture.__DSharp_Record_0;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteGeneratedCronTests
{
    private const string App = "generated-cron-restart";
    private const string Name = "nightly";
    private const string Revision = "r1";
    private const string Target = "reminders";
    private const string Implementation = "reminders.default";
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly DateTimeOffset Activation = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Cutoff = Activation.AddMinutes(3);
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(20);
    private static readonly ActorSqliteRetryPolicy Retry = new(2, TimeSpan.FromSeconds(7), true);

    [Fact]
    public async Task ReopeningRunsTheGeneratedHandlerThroughTheOriginalInvocation()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-generated-cron-");
        var path = Path.Combine(directory.FullName, "actors.db");
        ActorSqliteDatabase.OpenAndBind(path, App).Dispose();
        var store = new ActorSqliteScheduleStore(path, App);
        var clock = new Clock(Cutoff);
        try
        {
            await using (var inert = await Start(path, clock, bindSchedule: false))
            {
                Assert.Null(store.Read(Name));
                Assert.Empty(inert.Intake.OpenOwnership(Lease).ReadEligibleInvocations(2));
                Assert.Empty(inert.Provider.Inputs);
            }

            Occurrence occurrence;
            await using (var first = await Start(path, clock, bindSchedule: true))
            {
                Assert.Null(store.Read(Name));
                Assert.Equal(Activation, first.Initialize().Progress);
                Assert.True(first.Recover());
                occurrence = ReadOccurrence(path);
                Assert.Equal((App, Name, Revision, Cutoff.UtcTicks),
                    (occurrence.Application, occurrence.Schedule, occurrence.Revision, occurrence.Ticks));
                Assert.Equal([occurrence.Invocation], first.Intake.OpenOwnership(Lease).ReadEligibleInvocations(2));
                var work = Assert.IsType<ActorSqlitePinnedWork>(ActorSqlitePinnedWorkReader.Read(path, App, occurrence.Invocation));
                Assert.Equal((Target, Implementation, "dispatch"), (work.RequestedActorId, work.SelectedActorId, work.Operation));
                Assert.Equal("""{"amount":21}"""u8.ToArray(), work.Payload);
                Assert.Empty(first.Provider.Inputs);
            }

            ActorSqliteLease expired;
            await using (var claimant = await Start(path, clock, bindSchedule: true))
            {
                var restored = claimant.Initialize();
                Assert.Equal((Cutoff, 2L), (restored.Progress, restored.DiscardedCount));
                Assert.True(claimant.Recover());
                Assert.Equal(occurrence, ReadOccurrence(path));
                var ownership = claimant.Intake.OpenOwnership(Lease);
                Assert.Equal([occurrence.Invocation], ownership.ReadEligibleInvocations(2));
                expired = Assert.IsType<ActorSqliteClaim>(ownership.Claim(occurrence.Invocation)).Lease;
                Assert.Empty(claimant.Provider.Inputs);
            }

            await using var resumed = await Start(path, clock, bindSchedule: true);
            var executor = (ActorSqliteTargetedExecutor<Reader>)New(typeof(ActorSqliteTargetedExecutor<Reader>),
                resumed.Host, resumed.Intake, Lease);
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await executor.TryRunAsync(occurrence.Invocation)).Status);
            clock.Now = new(expired.UntilUtcTicks, TimeSpan.Zero);
            var resumedOwnership = resumed.Intake.OpenOwnership(Lease);
            Assert.True(resumedOwnership.RecoverExpired(expired));
            var rescheduled = Assert.IsType<ActorSqliteAttemptExit>(resumedOwnership.ReadExit(expired));
            Assert.Equal(ActorSqliteExitDisposition.Rescheduled, rescheduled.Disposition);
            Assert.Equal((clock.Now + Retry.Delay).UtcTicks, rescheduled.EligibleAtUtcTicks);
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await executor.TryRunAsync(occurrence.Invocation)).Status);
            Assert.Empty(resumed.Provider.Inputs);

            clock.Now += Retry.Delay;
            var result = await executor.TryRunAsync(occurrence.Invocation);
            Assert.Equal(ActorSqliteExecutionStatus.Exited, result.Status);
            var exit = Assert.IsType<ActorSqliteAttemptExit>(result.Exit);
            Assert.Equal(ActorSqliteExitDisposition.Completed, exit.Disposition);
            Assert.Equal(occurrence.Invocation, exit.Work.InvocationId);
            Assert.Equal((Target, Implementation), (exit.Work.RequestedActorId, exit.Work.SelectedActorId));
            var completion = Member(exit, "Completion");
            Assert.NotNull(completion);
            Assert.Equal("43"u8.ToArray(), Assert.IsType<byte[]>(Member(completion, "Payload")));
            Assert.Equal([21], resumed.Provider.Inputs);
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await executor.TryRunAsync(occurrence.Invocation)).Status);
            Assert.Equal([21], resumed.Provider.Inputs);
            Assert.Equal(occurrence, ReadOccurrence(path));
            var state = Assert.IsType<ActorSqliteScheduleState>(store.Read(Name));
            Assert.Equal((Cutoff, 2L), (state.Progress, state.DiscardedCount));
        }
        finally
        {
            Directory.Delete(directory.FullName, recursive: true);
        }
    }

    private static async Task<ReadyHost> Start(string path, Clock clock, bool bindSchedule)
    {
        var provider = new Provider();
        var config = new __DSharp_Hosting.ApplicationConfig();
        CronRestart.configure(config, provider);
        var recipe = config.GetDeclaration<Reader, Request, int>().Recipe;
        var intake = new ActorSqliteTargetedIntake(path, App, TimeSpan.FromDays(1), clock,
            retryPolicies: new Dictionary<string, ActorSqliteRetryPolicy> { [Target] = Retry });
        var declaration = New(Core("CheckedHostDeclaration`3", typeof(Reader), typeof(Request), typeof(int)),
            recipe.Target, recipe.ResourceInterface, provider, recipe.RequiresDispatcher, recipe.CreateActor, recipe.InvokeHandle);
        Set(declaration, "DefaultActorType", recipe.ActorType);
        var descriptor = Core("CheckedHostCronDescriptor");
        // Project the checked metadata verified by GeneratedCronFixtureTests into the internal embedding.
        Set(declaration, "CronDescriptors", ArrayOf(descriptor, New(descriptor, Name, recipe.ActorType, recipe.MessageType, "* * * * *")));

        var output = Core("TargetedJsonContract`1", typeof(int)).GetMethod("Scalar", Members)!.Invoke(null, ["answer", false]);
        var route = New(Core("TargetedIntakeRoute`2", typeof(Request), typeof(int)), recipe.Target, Target,
            Implementation, InputContract(), output);
        var checkedRoute = New(Core("CheckedTargetedRoute`2", typeof(Request), typeof(int)), route, null);
        var dispatcher = New(Core("CheckedTargetedDispatcher"), App, intake, ArrayOf(Core("CheckedTargetedRoute"), checkedRoute));

        object? scheduleSet = null;
        if (bindSchedule)
        {
            var schedule = Core("CheckedHostSchedule");
            var runOnce = Core("ScheduleRecoveryPolicy").GetProperty("RunOnce", Members)!.GetValue(null);
            scheduleSet = New(Core("CheckedHostScheduleSet"), App, intake, ArrayOf(schedule,
                New(schedule, Name, Revision, recipe.Target, Target, recipe.ActorType, Name, new Request(21), Activation, runOnce)));
        }

        var host = New(Core("CheckedApplicationHost`1", typeof(Reader)));
        var start = host.GetType().GetMethod("StartRoutesWithSchedulesAsync", Members)!.MakeGenericMethod(typeof(Provider));
        var parameters = start.GetParameters();
        var declarations = ArrayOf(Core("CheckedHostRegistration`1", typeof(Reader)), declaration);
        var opened = New(Core("OpenedHostProvider`1", typeof(Reader)), provider, (Func<ValueTask>)(() => ValueTask.CompletedTask));
        var openResult = New(parameters[5].ParameterType.GetMethod("Invoke")!.ReturnType, opened);
        var ready = (Task)start.Invoke(host, [provider, ConstantDelegate(parameters[1].ParameterType, declarations),
            Settings(), "default", Array.Empty<KeyValuePair<string, string>>(),
            ConstantDelegate(parameters[5].ParameterType, openResult), scheduleSet, CancellationToken.None, dispatcher])!;
        await ready;
        Assert.Null(Member(ready, "Result"));
        return new(host, intake, provider);
    }

    private static Occurrence ReadOccurrence(string path)
    {
        using var connection = ActorSqliteDatabase.OpenBound(path, App);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT application_id, name, revision, scheduled_utc_ticks, invocation_id
            FROM actor_schedule_occurrences
            """;
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        var occurrence = new Occurrence(reader.GetString(0), reader.GetString(1), reader.GetString(2),
            reader.GetInt64(3), reader.GetString(4));
        Assert.False(reader.Read());
        return occurrence;
    }

    private static object InputContract()
    {
        var factory = Core("TargetedJsonContract`1", typeof(Request)).GetMethod("InputRecord", Members)!;
        var materializer = factory.GetParameters()[3].ParameterType;
        var record = Expression.Parameter(materializer.GetMethod("Invoke")!.GetParameters()[0].ParameterType);
        var value = Expression.Convert(Expression.Call(record, record.Type.GetMethod("ValueAt", Members)!,
            Expression.Constant(0)), typeof(int));
        var create = Expression.New(typeof(Request).GetConstructor([typeof(int)])!, value);
        return factory.Invoke(null, ["request", Schema("amount"), (Func<Request, object?[]>)(message => [message.amount]),
            Expression.Lambda(materializer, create, record).Compile()])!;
    }

    private static object Schema(string? fieldName = null)
    {
        var field = Core("JsonRecordField");
        var fields = fieldName is null ? ArrayOf(field) : ArrayOf(field,
            New(field, fieldName, Enum.Parse(Core("JsonRecordFieldKind"), "Integer"), false, null, null));
        return New(Core("JsonScalarRecordSchema"), fields);
    }

    private static object Settings()
    {
        var constructor = Core("ConfigurationRegistration").GetConstructors(Members).Single();
        var parameters = constructor.GetParameters();
        var profile = parameters[1].ParameterType.GetGenericArguments().Single();
        var bindings = ArrayOf(parameters[2].ParameterType.GetGenericArguments().Single());
        var settings = Expression.New(constructor, Expression.Constant(Schema()),
            Expression.Convert(Expression.Constant(ArrayOf(profile, New(profile, "default", null))), parameters[1].ParameterType),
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
    private static object? Member(object owner, string name) => owner.GetType().GetProperty(name, Members)!.GetValue(owner);
    private static void Set(object owner, string name, object value) => owner.GetType().GetProperty(name, Members)!.SetValue(owner, value);

    private static Array ArrayOf(Type type, params object[] values)
    {
        var array = Array.CreateInstance(type, values.Length);
        for (var index = 0; index < values.Length; index++) array.SetValue(values[index], index);
        return array;
    }

    private sealed record Occurrence(string Application, string Schedule, string Revision, long Ticks, string Invocation);

    private sealed record ReadyHost(object Host, ActorSqliteTargetedIntake Intake, Provider Provider) : IAsyncDisposable
    {
        internal ActorSqliteScheduleState Initialize() => Assert.IsType<ActorSqliteScheduleState>(
            Invoke("InitializeSchedule", Name, CancellationToken.None));

        internal bool Recover()
        {
            var scan = Assert.IsType<ActorSqliteScheduleStore.BoundRecovery>(
                Invoke("BeginScheduleRecovery", Name, Cutoff, CancellationToken.None));
            while (!scan.Advance(2)) { }
            return scan.Commit();
        }

        private object? Invoke(string method, params object?[] arguments) =>
            typeof(ActorSqliteTargetedIntake).GetMethod(method, Members)!.MakeGenericMethod(typeof(Reader))
                .Invoke(Intake, [Host, .. arguments]);

        public async ValueTask DisposeAsync() => await (Task)Host.GetType().GetMethod("StopAsync", Members)!.Invoke(Host, null)!;
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>, Reader
    {
        internal List<int> Inputs { get; } = [];
        public int __dsharp_method_read(int value)
        {
            Inputs.Add(value);
            return value * 2;
        }
    }
}
