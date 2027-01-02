using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteBoundScheduleRemovalTests
{
    private const string App = "checked-schedule-removal";
    private const string Name = "nightly";
    private const string Target = "reminders";
    private const string ChildDirectory = "DSHARP_BOUND_SCHEDULE_REMOVAL_CHILD";
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly DateTimeOffset Activation = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset QueuedAt = Activation.AddMinutes(2);
    private static readonly DateTimeOffset Boundary = Activation.AddMinutes(4);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(45);
    private static readonly ActorSqliteRetryPolicy Retry = new(3, TimeSpan.FromSeconds(7), true);
    private static readonly Definition Initial = new("r1", Activation, "* * * * *", 42, Retry);
    private static readonly Definition Replacement = Initial with { Revision = "r2", Activation = Boundary };

    [Fact]
    public async Task RemovalPreservesTheQueuedOccurrenceAndFencesOldScansAfterReopen()
    {
        using var file = new StoreFile();
        string invocation;
        await using (var current = await Start(file, Initial))
        {
            invocation = QueueOne(file, current);
            Assert.Throws<ArgumentException>(() => current.Deactivate(Boundary.ToOffset(TimeSpan.FromHours(1))));
            Assert.False(current.Deactivate(QueuedAt.AddTicks(-1)));
            AssertActive(file, invocation);
            var stale = Complete(current.Begin(Boundary));
            Assert.True(current.Deactivate(Boundary));
            Assert.False(stale.Commit());

            await using var replacement = await Start(file, Replacement);
            Assert.False(replacement.Activate(stale));
        }

        AssertRemoved(file, invocation);
        await using var old = await Start(file, Initial with { Activation = Boundary });
        Assert.False(old.Deactivate(Boundary));
        Assert.Throws<InvalidOperationException>(() => old.Initialize());
        await using var tooEarly = await Start(file, Replacement with { Activation = Boundary.AddTicks(-1) });
        Assert.Throws<InvalidOperationException>(() => tooEarly.Initialize());
        await using var fresh = await Start(file, Replacement);
        Assert.Equal(Boundary, fresh.Initialize().Progress);
        Assert.Equal(0L, file.Store.Read(Name)!.DiscardedCount);
        Assert.False(old.Deactivate(Boundary));
        Assert.True(Complete(fresh.Begin(Boundary.AddMinutes(1))).Commit());
        Assert.Equal(2, file.Count("actor_schedule_occurrences"));
        Assert.Equal(Boundary.AddMinutes(1).UtcTicks,
            file.Query("SELECT scheduled_utc_ticks FROM actor_schedule_occurrences WHERE revision = 'r2'"));

        var clock = new Clock(Boundary);
        var queue = new ActorSqliteTargetedOwnership(file.Path, App, TimeSpan.FromSeconds(10), clock);
        var lease = Assert.IsType<ActorSqliteClaim>(queue.Claim(invocation)).Lease;
        clock.Now = new(lease.UntilUtcTicks, TimeSpan.Zero);
        Assert.True(queue.RecoverExpired(lease));
        Assert.Null(queue.Claim(invocation));
        clock.Now += Retry.Delay;
        var retry = Assert.IsType<ActorSqliteClaim>(queue.Claim(invocation)).Lease;
        Assert.Equal(lease.InvocationId, retry.InvocationId);
        Assert.NotEqual(lease.AttemptId, retry.AttemptId);
    }

    [Fact]
    public async Task RemovalRequiresReadyOwnershipAndTheExactStoredBinding()
    {
        using var file = new StoreFile();
        using var foreign = new StoreFile();
        await using var original = await Start(file, Initial);
        var invocation = QueueOne(file, original);
        await using var foreignHost = await Start(foreign, Initial);
        Assert.Throws<InvalidOperationException>(() => original.Deactivate(Boundary, foreignHost.Intake));
        Assert.False(foreignHost.Deactivate(Boundary));

        foreach (var changed in new[]
        {
            Initial with { Input = 17 },
            Initial with { Retry = Retry with { Delay = TimeSpan.FromSeconds(9) } },
            Initial with { Expression = "0 * * * *" },
            Initial with { Revision = "different" }
        })
        {
            await using var incompatible = await Start(file, changed);
            Assert.False(incompatible.Deactivate(Boundary));
            AssertActive(file, invocation);
        }

        await original.DisposeAsync();
        Assert.Throws<InvalidOperationException>(() => original.Deactivate(Boundary));
        AssertActive(file, invocation);
        file.Query("DELETE FROM actor_schedule_bindings");
        await using var missingBinding = await Start(file, Initial);
        Assert.False(missingBinding.Deactivate(Boundary));
        Assert.Equal("r1", file.Store.Read(Name)!.Definition.Revision);
        Assert.Equal(0, file.Count("actor_schedule_retired_revisions"));
        Assert.Equal(invocation, file.QueuedInvocation);
        Assert.True(file.Store.Deactivate(Name, Initial.Revision, Boundary));
        AssertRemoved(file, invocation);
    }

    [Fact]
    public async Task RemovalAndReplacementCannotBothRetireTheSameCheckedRevision()
    {
        using var file = new StoreFile();
        await using var current = await Start(file, Initial);
        await using var replacement = await Start(file, Replacement);
        var invocation = QueueOne(file, current);
        var scan = Complete(current.Begin(Boundary));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Race(Func<bool> operation)
        {
            await release.Task;
            return await Task.Run(operation);
        }

        var attempts = new[] { Race(() => current.Deactivate(Boundary)), Race(() => replacement.Activate(scan)) };
        release.SetResult();
        var results = await Task.WhenAll(attempts).WaitAsync(Deadline);
        Assert.Single(results, value => value);
        if (results[0])
        {
            AssertRemoved(file, invocation);
        }
        else
        {
            Assert.Equal("r2", file.Store.Read(Name)!.Definition.Revision);
            Assert.Equal("r2", file.Query("SELECT revision FROM actor_schedule_bindings"));
            Assert.Equal(1, file.Count("actor_schedule_retired_revisions"));
            Assert.Equal(2, file.Count("actor_invocations"));
            Assert.Equal(invocation, file.QueuedInvocation);
            Assert.False(current.Deactivate(Boundary));
        }
    }

    [Fact]
    public async Task CancellationAndBindingCascadeFailureRollBackCheckedRemoval()
    {
        using var file = new StoreFile();
        await using var host = await Start(file, Initial);
        var invocation = QueueOne(file, host);
        file.Query("""
            CREATE TRIGGER refuse_binding_removal BEFORE DELETE ON actor_schedule_bindings
            BEGIN SELECT RAISE(ABORT, 'binding removal refused'); END;
            """);
        Assert.Contains("binding removal refused",
            Assert.Throws<SqliteException>(() => host.Deactivate(Boundary)).Message);
        AssertActive(file, invocation);
        file.Query("DROP TRIGGER refuse_binding_removal");

        using var cancellation = new CancellationTokenSource();
        var store = new ActorSqliteScheduleStore(file.Path, App, beforeCommit: cancellation.Cancel);
        Assert.Throws<OperationCanceledException>(() => host.DeactivateAt(store, cancellation.Token));
        AssertActive(file, invocation);
        Assert.True(host.Deactivate(Boundary));
        AssertRemoved(file, invocation);
    }

    [Fact]
    public Task ProcessDeathBeforeCommitKeepsCheckedSchedule() => CrashAtCommit(after: false);

    [Fact]
    public Task ProcessDeathAfterCommitKeepsRetirementAndQueuedWork() => CrashAtCommit(after: true);

    private static async Task CrashAtCommit(bool after)
    {
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } directory)
        {
            using var existing = new StoreFile(directory);
            await using var writer = await Start(existing, Initial);
            void Hold()
            {
                File.WriteAllText(Path.Combine(directory, "ready"), "ready");
                using var never = new ManualResetEventSlim();
                Assert.True(never.Wait(TimeSpan.FromMinutes(1)), "The parent did not stop the writer.");
            }
            var store = new ActorSqliteScheduleStore(existing.Path, App,
                beforeCommit: after ? null : Hold, afterCommit: after ? Hold : null);
            writer.DeactivateAt(store, CancellationToken.None);
            throw new InvalidOperationException("The writer returned before it was stopped.");
        }

        using var file = new StoreFile();
        string invocation;
        await using (var host = await Start(file, Initial)) invocation = QueueOne(file, host);
        var test = after ? nameof(ProcessDeathAfterCommitKeepsRetirementAndQueuedWork)
            : nameof(ProcessDeathBeforeCommitKeepsCheckedSchedule);
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "vstest", typeof(ActorSqliteBoundScheduleRemovalTests).Assembly.Location,
                $"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteBoundScheduleRemovalTests).FullName}.{test}" }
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
        if (!after)
        {
            AssertActive(file, invocation);
            await using var reopened = await Start(file, Initial);
            Assert.True(reopened.Deactivate(Boundary));
        }
        AssertRemoved(file, invocation);
    }

    private static void AssertActive(StoreFile file, string invocation)
    {
        var state = Assert.IsType<ActorSqliteScheduleState>(file.Store.Read(Name));
        Assert.Equal(("r1", QueuedAt, 1L), (state.Definition.Revision, state.Progress, state.DiscardedCount));
        Assert.Equal("r1", file.Query("SELECT revision FROM actor_schedule_bindings"));
        Assert.Equal(0, file.Count("actor_schedule_retired_revisions"));
        Assert.Equal(1, file.Count("actor_invocations"));
        Assert.Equal(invocation, file.QueuedInvocation);
    }

    private static void AssertRemoved(StoreFile file, string invocation)
    {
        Assert.Null(file.Store.Read(Name));
        Assert.Equal(0, file.Count("actor_schedule_bindings"));
        Assert.Equal(1, file.Count("actor_schedule_retired_revisions"));
        Assert.Equal("r1", file.Query("SELECT revision FROM actor_schedule_retired_revisions"));
        Assert.Equal(Boundary.UtcTicks, file.Query("SELECT finalized_utc_ticks FROM actor_schedule_retired_revisions"));
        Assert.Equal(1L, file.Query("SELECT discarded_count FROM actor_schedule_retired_revisions"));
        Assert.Equal(1, file.Count("actor_schedule_occurrences"));
        Assert.Equal(1, file.Count("actor_invocations"));
        Assert.Equal(invocation, file.QueuedInvocation);
    }

    private static string QueueOne(StoreFile file, ReadyHost host)
    {
        host.Initialize();
        Assert.True(Complete(host.Begin(QueuedAt)).Commit());
        return file.QueuedInvocation;
    }

    private static ActorSqliteScheduleStore.BoundRecovery Complete(ActorSqliteScheduleStore.BoundRecovery scan)
    {
        while (!scan.Advance(2)) { }
        return scan;
    }

    private sealed record Definition(string Revision, DateTimeOffset Activation, string Expression, int Input,
        ActorSqliteRetryPolicy Retry);

    private static async Task<ReadyHost> Start(StoreFile file, Definition definition)
    {
        var provider = new Provider();
        var intake = new ActorSqliteTargetedIntake(file.Path, App, TimeSpan.FromDays(1),
            retryPolicies: new Dictionary<string, ActorSqliteRetryPolicy> { [Target] = definition.Retry });
        var declaration = New(Core("CheckedHostDeclaration`3", typeof(IProvider), typeof(Message), typeof(int)),
            Target, "Provider", provider, false,
            (Func<IProvider, object?, object>)((_, _) => throw new InvalidOperationException("Removal created an actor.")),
            (Func<object, Message, Task<int>>)((_, _) => throw new InvalidOperationException("Removal invoked an actor.")));
        declaration.GetType().GetProperty("DefaultActorType", Members)!.SetValue(declaration, typeof(Actor));
        var descriptorType = Core("CheckedHostCronDescriptor");
        var descriptor = New(descriptorType, Name, typeof(Actor), typeof(Message), definition.Expression);
        declaration.GetType().GetProperty("CronDescriptors", Members)!.SetValue(declaration, ArrayOf(descriptorType, descriptor));

        var route = New(Core("TargetedIntakeRoute`2", typeof(Message), typeof(int)), Target, Target, "reminder-handler",
            MakeInputCodec(), Call(Core("TargetedJsonContract`1", typeof(int)).GetMethod("Scalar", Members)!, null, "result", false));
        var checkedRoute = New(Core("CheckedTargetedRoute`2", typeof(Message), typeof(int)), route, null);
        var dispatcher = New(Core("CheckedTargetedDispatcher"), App, intake, ArrayOf(Core("CheckedTargetedRoute"), checkedRoute));
        var scheduleType = Core("CheckedHostSchedule");
        var policy = Core("ScheduleRecoveryPolicy").GetProperty("RunOnce", Members)!.GetValue(null);
        var schedule = New(scheduleType, Name, definition.Revision, Target, Target, typeof(Actor), Name,
            new Message(definition.Input), definition.Activation, policy);
        var set = New(Core("CheckedHostScheduleSet"), App, intake, ArrayOf(scheduleType, schedule));
        var host = New(Core("CheckedApplicationHost`1", typeof(IProvider)));
        var start = host.GetType().GetMethod("StartRoutesWithSchedulesAsync", Members)!.MakeGenericMethod(typeof(Provider));
        var parameters = start.GetParameters();
        var routes = ArrayOf(Core("CheckedHostRegistration`1", typeof(IProvider)), declaration);
        var opened = New(Core("OpenedHostProvider`1", typeof(IProvider)), provider, (Func<ValueTask>)(() => ValueTask.CompletedTask));
        var openResult = New(parameters[5].ParameterType.GetMethod("Invoke")!.ReturnType, opened);
        var ready = (Task)Call(start, host, provider, ConstantDelegate(parameters[1].ParameterType, routes),
            Settings(), "default", Array.Empty<KeyValuePair<string, string>>(),
            ConstantDelegate(parameters[5].ParameterType, openResult), set, CancellationToken.None, dispatcher)!;
        await ready;
        Assert.Null(ready.GetType().GetProperty("Result")!.GetValue(ready));
        return new(host, intake, definition.Retry);
    }

    private static object MakeInputCodec()
    {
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
        return Call(inputRecord, null, "reminder-input", schema,
            (Func<Message, object?[]>)(value => [value.Amount]), materialize)!;
    }

    private sealed record ReadyHost(object Host, ActorSqliteTargetedIntake Intake, ActorSqliteRetryPolicy Retry) : IAsyncDisposable
    {
        internal ActorSqliteScheduleState Initialize() => Assert.IsType<ActorSqliteScheduleState>(
            Call(IntakeMethod("InitializeSchedule"), Intake, Host, Name, CancellationToken.None));

        internal ActorSqliteScheduleStore.BoundRecovery Begin(DateTimeOffset cutoff) => Assert.IsType<ActorSqliteScheduleStore.BoundRecovery>(
            Call(IntakeMethod("BeginScheduleRecovery"), Intake, Host, Name, cutoff, CancellationToken.None));

        internal bool Activate(ActorSqliteScheduleStore.BoundRecovery scan) => Assert.IsType<bool>(
            Call(IntakeMethod("ActivateScheduleRevision"), Intake, scan, Host, Name, CancellationToken.None));

        internal bool Deactivate(DateTimeOffset boundary, ActorSqliteTargetedIntake? intake = null) => Assert.IsType<bool>(
            Call(IntakeMethod("DeactivateSchedule"), intake ?? Intake, Host, Name, boundary, CancellationToken.None));

        internal bool DeactivateAt(ActorSqliteScheduleStore store, CancellationToken cancellationToken)
        {
            var frozen = Call(Host.GetType().GetMethod("GetSchedule", Members)!, Host, Name, Intake);
            return Assert.IsType<bool>(Call(typeof(ActorSqliteScheduleStore).GetMethod("DeactivateBound", Members)!,
                store, frozen, Retry, Boundary, cancellationToken));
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
        for (var index = 0; index < values.Length; index++) array.SetValue(values[index], index);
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
            if (directory is null) owned = System.IO.Directory.CreateTempSubdirectory("dsharp-bound-removal-");
            Directory = directory ?? owned!.FullName;
            if (owned is not null) ActorSqliteDatabase.OpenAndBind(Path, App).Dispose();
        }

        internal string Directory { get; }
        internal string Path => System.IO.Path.Combine(Directory, "actors.db");
        internal ActorSqliteScheduleStore Store => new(Path, App);
        internal int Count(string table) => checked((int)Assert.IsType<long>(Query($"SELECT count(*) FROM {table}")));
        internal string QueuedInvocation => Assert.IsType<string>(Query("""
            SELECT invocation_id FROM actor_schedule_occurrences
            WHERE revision = 'r1' ORDER BY scheduled_utc_ticks LIMIT 1
            """));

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
