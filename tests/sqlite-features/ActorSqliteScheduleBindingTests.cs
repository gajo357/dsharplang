using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteScheduleBindingTests
{
    private const string App = "schedule-binding";
    private const string Name = "hourly";
    private const string LocalKey = "Demo.Orders";
    private const string ChildDirectory = "DSHARP_SQLITE_SCHEDULE_BINDING_CHILD_DIRECTORY";
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly DateTimeOffset Activation = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Cutoff = Activation.AddMinutes(3);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(45);
    private static readonly ActorSqliteRetryPolicy Retry = new(3, TimeSpan.FromSeconds(7), true);

    [Fact]
    public async Task BindsOnlyTheReadyHostOwnedByThisIntakeAndPreservesProgressOnReopen()
    {
        using var file = new StoreFile();
        var options = new ScheduleOptions(Retry: Retry);
        await using (var first = await Start(file, options))
        {
            Assert.Throws<InvalidOperationException>(() => first.Initialize(file.Intake(options)));
            Assert.Equal(0, file.Count("actor_invocations"));
            Assert.Equal(0, file.Count("actor_schedule_bindings", exists: false));
            Assert.Equal(Activation, first.Initialize().Progress);
            Assert.Equal(Activation, file.ScheduleStore.Read(Name)!.Progress);
            Assert.Equal(1, file.Count("actor_schedule_bindings"));
            Assert.Equal("orders", file.Query("SELECT target_id FROM actor_schedule_bindings"));
            Assert.Equal("orders.default", file.Query("SELECT implementation_id FROM actor_schedule_bindings"));
            Assert.Equal(first.Contract, Assert.IsType<byte[]>(file.Query("SELECT contract FROM actor_schedule_bindings")));
            Assert.Equal("{\"amount\":42}", Encoding.UTF8.GetString(
                Assert.IsType<byte[]>(file.Query("SELECT payload FROM actor_schedule_bindings"))));
            Assert.Equal(Retry.MaxAttempts, Assert.IsType<long>(file.Query("SELECT max_attempts FROM actor_schedule_bindings")));
            Assert.Equal(Retry.Delay.Ticks, file.Query("SELECT delay_ticks FROM actor_schedule_bindings"));
            Assert.Equal(1L, file.Query("SELECT retry_effects FROM actor_schedule_bindings"));
            await first.DisposeAsync();
            Assert.Throws<InvalidOperationException>(() => first.Initialize());
        }

        // Supply persisted progress as a fixture until the bound occurrence entry is implemented.
        file.Query($"UPDATE actor_schedule_state SET progress_utc_ticks = {Cutoff.UtcTicks}, discarded_count = 2");
        await using var reopened = await Start(file, options);
        var retained = reopened.Initialize();
        Assert.Equal(Cutoff, retained.Progress);
        Assert.Equal(2, retained.DiscardedCount);
        Assert.Equal(1, file.Count("actor_schedule_bindings"));
        Assert.Equal(0, file.Count("actor_invocations"));
    }

    [Theory]
    [InlineData("target")]
    [InlineData("implementation")]
    [InlineData("contract")]
    [InlineData("payload")]
    [InlineData("retry policy")]
    [InlineData("cron expression")]
    [InlineData("recovery policy")]
    [InlineData("revision")]
    public async Task RefusesChangedDefinitionWithoutWritingOrExposingPayload(string field)
    {
        using var file = new StoreFile();
        var initial = new ScheduleOptions(Retry: Retry);
        await using (var original = await Start(file, initial)) original.Initialize();
        var changed = field switch
        {
            "target" => initial with { Target = "another-target" },
            "implementation" => initial with { Implementation = "another-implementation" },
            "contract" => initial with { ResultContract = "another-result" },
            "payload" => initial with { Amount = 1234567 },
            "retry policy" => initial with { Retry = Retry with { RetryEffects = false } },
            "cron expression" => initial with { Cron = "0 * * * *" },
            "recovery policy" => initial with { Recovery = "Skip" },
            "revision" => initial with { Revision = "r2" },
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };
        await using var reopened = await Start(file, changed);
        var error = Assert.Throws<InvalidOperationException>(() => reopened.Initialize());
        Assert.Contains("'hourly'", error.Message);
        Assert.Contains($"'{changed.Revision}'", error.Message);
        Assert.EndsWith($"{field}.", error.Message);
        Assert.DoesNotContain("1234567", error.Message);
        Assert.DoesNotContain("amount", error.Message);
        Assert.Equal(1, file.Count("actor_schedule_bindings"));
        Assert.Equal(Activation, file.ScheduleStore.Read(Name)!.Progress);
        Assert.Equal(0, file.Count("actor_invocations"));
    }

    [Fact]
    public async Task CompetingHostsCanOnlyCommitOneExactBinding()
    {
        using var file = new StoreFile();
        await using var first = await Start(file, new(Amount: 17));
        await using var second = await Start(file, new(Amount: 37));
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Bind(ReadyHost host)
        {
            await barrier.Task;
            try { host.Initialize(); return true; }
            catch (InvalidOperationException error) when (error.Message.EndsWith("payload.", StringComparison.Ordinal))
            {
                return false;
            }
        }
        var contenders = new[] { Task.Run(() => Bind(first)), Task.Run(() => Bind(second)) };
        barrier.SetResult();
        var results = await Task.WhenAll(contenders).WaitAsync(Deadline);
        Assert.Single(results, committed => committed);
        Assert.Equal(1, file.Count("actor_schedule_state"));
        Assert.Equal(1, file.Count("actor_schedule_bindings"));
        var bytes = Assert.IsType<byte[]>(file.Query("SELECT payload FROM actor_schedule_bindings"));
        Assert.Equal(results[0] ? "{\"amount\":17}" : "{\"amount\":37}", Encoding.UTF8.GetString(bytes));
        Assert.Equal(0, file.Count("actor_invocations"));
    }

    [Fact]
    public async Task KeepsLegacyRowsSeparateAndFencesCallerSuppliedWorkOnBoundRows()
    {
        using var file = new StoreFile();
        var store = file.ScheduleStore;
        var legacy = new ScheduleOptions(Name: "legacy");
        Call(StoreMethod("Initialize"), store, legacy.Name, legacy.Revision, legacy.Cron, null, null,
            Recovery(legacy.Recovery), Activation);
        await using var legacyHost = await Start(file, legacy);
        Assert.EndsWith("missing stored queue binding.", Assert.Throws<InvalidOperationException>(() => legacyHost.Initialize()).Message);
        Assert.Equal(8L, file.Version);

        var options = new ScheduleOptions();
        await using var host = await Start(file, options);
        host.Initialize();
        Assert.Throws<InvalidOperationException>(() => Call(StoreMethod("Initialize"), store,
            options.Name, options.Revision, options.Cron, null, null, Recovery(options.Recovery), Activation));
        var boundScan = Scan(store, Name);
        Assert.False(CommitLegacy(store, boundScan, host.Route));
        Assert.False(Assert.IsType<bool>(Call(
            StoreMethod("ActivateRevision").MakeGenericMethod(typeof(Message), typeof(int)),
            store, boundScan, "r2", options.Cron, null, null, Recovery(options.Recovery),
            host.Route, new Message(99), null, CancellationToken.None)));
        Assert.Equal(0, file.Count("actor_invocations"));
        Assert.Equal(Activation, store.Read(Name)!.Progress);

        Assert.True(CommitLegacy(store, Scan(store, legacy.Name), legacyHost.Route));
        Assert.Equal(1, file.Count("actor_invocations"));
        Assert.True(store.Deactivate(Name, options.Revision, Cutoff));
        Assert.Equal(11L, file.Version);
        Assert.Equal(0, file.Count("actor_schedule_bindings"));
        Assert.Equal(1, file.Count("actor_invocations"));
        Assert.EndsWith("retired revision or finalized boundary.",
            Assert.Throws<InvalidOperationException>(() => host.Initialize()).Message);
        Assert.Null(store.Read(Name));
    }

    [Fact]
    public async Task CancellationRollsBackTheBindingAndSchemaUpgrade()
    {
        using var file = new StoreFile();
        await using var host = await Start(file, new());
        using var cancellation = new CancellationTokenSource();
        var store = new ActorSqliteScheduleStore(file.Path, App, beforeCommit: cancellation.Cancel);
        Assert.Throws<OperationCanceledException>(() =>
            Call(StoreMethod("InitializeBound"), store, host.Binding, null, cancellation.Token));
        Assert.Equal(4L, file.Version);
        Assert.Null(file.ScheduleStore.Read(Name));
        Assert.Equal(0, file.Count("actor_invocations"));
        Assert.Equal(Activation, host.Initialize().Progress);
    }

    [Fact]
    public Task ProcessDeathBeforeBindingCommitLeavesNoPartialDefinition() => CrashAtCommit(after: false);

    [Fact]
    public Task ProcessDeathAfterBindingCommitRecoversTheSameDefinition() => CrashAtCommit(after: true);

    private static async Task CrashAtCommit(bool after)
    {
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } directory)
        {
            using var existing = new StoreFile(directory);
            await using var writer = await Start(existing, new());
            void Pause()
            {
                File.WriteAllText(Path.Combine(directory, "paused"), "ready");
                using var never = new ManualResetEventSlim();
                Assert.True(never.Wait(TimeSpan.FromMinutes(1)), "Parent did not stop the child.");
            }
            var store = new ActorSqliteScheduleStore(existing.Path, App, beforeCommit: after ? null : Pause,
                afterCommit: after ? Pause : null);
            Call(StoreMethod("InitializeBound"), store, writer.Binding, null, CancellationToken.None);
            throw new InvalidOperationException("The child returned an acknowledgement.");
        }

        using var file = new StoreFile();
        var name = after ? nameof(ProcessDeathAfterBindingCommitRecoversTheSameDefinition)
            : nameof(ProcessDeathBeforeBindingCommitLeavesNoPartialDefinition);
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "vstest", typeof(ActorSqliteScheduleBindingTests).Assembly.Location,
                $"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteScheduleBindingTests).FullName}.{name}" }
        };
        start.Environment[ChildDirectory] = file.DirectoryPath;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        var marker = Path.Combine(file.DirectoryPath, "paused");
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
        Assert.Equal(after ? 11L : 4L, file.Version);
        Assert.Equal(after ? 1 : 0, file.Count("actor_schedule_state", after));
        Assert.Equal(after ? 1 : 0, file.Count("actor_schedule_bindings", after));
        Assert.Equal(0, file.Count("actor_invocations"));

        await using var reopened = await Start(file, new());
        Assert.Equal(Activation, reopened.Initialize().Progress);
        Assert.Equal(1, file.Count("actor_schedule_state"));
        Assert.Equal(1, file.Count("actor_schedule_bindings"));
        Assert.Equal(0, file.Count("actor_invocations"));
    }

    private static ActorSqliteScheduleRecovery Scan(ActorSqliteScheduleStore store, string name)
    {
        var scan = store.BeginRecovery(name, null, Cutoff);
        while (!scan.Advance(3)) { }
        return scan;
    }

    private static bool CommitLegacy(ActorSqliteScheduleStore store, ActorSqliteScheduleRecovery scan, object route) =>
        Assert.IsType<bool>(Call(StoreMethod("CommitRecovery").MakeGenericMethod(typeof(Message), typeof(int)),
            store, scan, route, new Message(99), null, CancellationToken.None));

    private static object Recovery(string policy) => Core("ScheduleRecoveryPolicy").GetProperty(policy, Static)!.GetValue(null)!;

    private sealed record ScheduleOptions(string Name = ActorSqliteScheduleBindingTests.Name, string Revision = "r1",
        string Target = "orders", string Implementation = "orders.default", string ResultContract = "result",
        string Cron = "* * * * *", string Recovery = "RunOnce", int Amount = 42, ActorSqliteRetryPolicy? Retry = null);

    private static async Task<ReadyHost> Start(StoreFile file, ScheduleOptions options)
    {
        var provider = new Provider();
        var store = file.Intake(options);
        var declaration = New(Core("CheckedHostDeclaration`3", typeof(IProvider), typeof(Message), typeof(int)),
            LocalKey, "Provider", provider, false, (Func<IProvider, object?, object>)((_, _) =>
                throw new InvalidOperationException("Binding cannot create an actor.")),
            (Func<object, Message, Task<int>>)((_, _) => throw new InvalidOperationException("Binding cannot run a handler.")));
        Set(declaration, "DefaultActorType", typeof(Actor));
        var descriptorType = Core("CheckedHostCronDescriptor");
        Set(declaration, "CronDescriptors", TypedArray(descriptorType,
            New(descriptorType, Name, typeof(Actor), typeof(Message), options.Cron)));

        var inputMethod = Core("TargetedJsonContract`1", typeof(Message)).GetMethod("InputRecord", Static)!;
        var materialize = Adapt(inputMethod.GetParameters()[3].ParameterType, args =>
            new Message((int)Call(args[0]!.GetType().GetMethod("ValueAt", Instance)!, args[0], 0)!));
        var input = Call(inputMethod, null, "input", Schema("amount"),
            (Func<Message, object?[]>)(value => [value.Amount]), materialize);
        var output = Call(Core("TargetedJsonContract`1", typeof(int)).GetMethod("Scalar", Static)!,
            null, options.ResultContract, false);
        var route = New(Core("TargetedIntakeRoute`2", typeof(Message), typeof(int)),
            LocalKey, options.Target, options.Implementation, input, output);
        var bound = New(Core("CheckedTargetedRoute`2", typeof(Message), typeof(int)), route, null);
        var dispatcher = New(Core("CheckedTargetedDispatcher"), App, store, TypedArray(Core("CheckedTargetedRoute"), bound));

        var scheduleType = Core("CheckedHostSchedule");
        var schedule = New(scheduleType, options.Name, options.Revision, LocalKey, options.Target,
            typeof(Actor), Name, new Message(options.Amount), Activation, Recovery(options.Recovery));
        var set = New(Core("CheckedHostScheduleSet"), App, store, TypedArray(scheduleType, schedule));
        var host = New(Core("CheckedApplicationHost`1", typeof(IProvider)));
        var start = host.GetType().GetMethod("StartRoutesWithSchedulesAsync", Instance)!.MakeGenericMethod(typeof(Provider));
        var parameters = start.GetParameters();
        var routes = TypedArray(Core("CheckedHostRegistration`1", typeof(IProvider)), declaration);
        var opened = New(Core("OpenedHostProvider`1", typeof(IProvider)), provider, (Func<ValueTask>)(() => ValueTask.CompletedTask));
        var ready = (Task)Call(start, host, provider, Adapt(parameters[1].ParameterType, _ => routes),
            Settings(), "default", Array.Empty<KeyValuePair<string, string>>(),
            Adapt(parameters[5].ParameterType, _ => New(parameters[5].ParameterType.GetMethod("Invoke")!.ReturnType, opened)),
            set, CancellationToken.None, dispatcher)!;
        await ready;
        Assert.Null(Member(ready, "Result"));
        return new(host, store, route, options.Name);
    }

    private sealed record ReadyHost(object Host, ActorSqliteTargetedIntake Intake, object Route, string Schedule) : IAsyncDisposable
    {
        internal object Binding => Call(Host.GetType().GetMethod("GetSchedule", Instance)!, Host, Schedule, Intake)!;
        internal byte[] Contract => Assert.IsType<ReadOnlyMemory<byte>>(Member(Route, "ContractMetadata")).ToArray();

        internal ActorSqliteScheduleState Initialize(ActorSqliteTargetedIntake? intake = null) =>
            Assert.IsType<ActorSqliteScheduleState>(Call(typeof(ActorSqliteTargetedIntake).GetMethod("InitializeSchedule", Instance)!
                .MakeGenericMethod(typeof(IProvider)), intake ?? Intake, Host, Schedule, CancellationToken.None));

        public async ValueTask DisposeAsync() => await (Task)Call(Host.GetType().GetMethod("StopAsync", Instance)!, Host)!;
    }

    private static object Schema(string? name = null)
    {
        var field = Core("JsonRecordField");
        return New(Core("JsonScalarRecordSchema"), name is null ? TypedArray(field) :
            TypedArray(field, New(field, name, Enum.Parse(Core("JsonRecordFieldKind"), "Integer"), false, null, null)));
    }

    private static object Settings()
    {
        var constructor = Core("ConfigurationRegistration").GetConstructors(Instance).Single();
        var parameters = constructor.GetParameters();
        var profile = parameters[1].ParameterType.GetGenericArguments().Single();
        var profiles = TypedArray(profile, New(profile, "default", null));
        var bindings = Array.CreateInstance(parameters[2].ParameterType.GetGenericArguments().Single(), 0);
        var settings = Expression.New(constructor, Expression.Constant(Schema()),
            Expression.Convert(Expression.Constant(profiles), parameters[1].ParameterType),
            Expression.Convert(Expression.Constant(bindings), parameters[2].ParameterType),
            Expression.Default(parameters[3].ParameterType),
            Expression.Convert(Expression.Constant((ReadOnlyMemory<byte>)"{}"u8.ToArray()), parameters[4].ParameterType),
            Expression.Default(parameters[5].ParameterType));
        return Expression.Lambda<Func<object>>(settings).Compile()();
    }

    private static MethodInfo StoreMethod(string name) => typeof(ActorSqliteScheduleStore).GetMethod(name, Instance)!;

    private static Type Core(string name, params Type[] arguments)
    {
        var type = typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;
        return arguments.Length == 0 ? type : type.MakeGenericType(arguments);
    }

    private static object New(Type type, params object?[] args) => Activator.CreateInstance(type, Instance, null, args, null)!;
    private static object? Member(object instance, string name) => instance.GetType().GetProperty(name, Instance)!.GetValue(instance);
    private static void Set(object instance, string name, object value) => instance.GetType().GetProperty(name, Instance)!.SetValue(instance, value);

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
        values.CopyTo(array, 0);
        return array;
    }

    private static Delegate Adapt(Type type, Func<object?[], object?> body)
    {
        var invoke = type.GetMethod("Invoke")!;
        var parameters = invoke.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType)).ToArray();
        var values = Expression.NewArrayInit(typeof(object), parameters.Select(parameter => Expression.Convert(parameter, typeof(object))));
        return Expression.Lambda(type, Expression.Convert(Expression.Invoke(Expression.Constant(body), values), invoke.ReturnType),
            parameters).Compile();
    }

    private sealed record Message(int Amount);
    private interface IProvider;
    private sealed class Provider : IProvider;
    private sealed class Actor;

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo? ownedDirectory;

        internal StoreFile(string? existingDirectory = null)
        {
            if (existingDirectory is null)
                ownedDirectory = Directory.CreateTempSubdirectory("dsharp-schedule-binding-");
            DirectoryPath = existingDirectory ?? ownedDirectory!.FullName;
            if (ownedDirectory is not null) ActorSqliteDatabase.OpenAndBind(Path, App).Dispose();
        }

        internal string DirectoryPath { get; }
        internal string Path => System.IO.Path.Combine(DirectoryPath, "actors.db");
        internal ActorSqliteScheduleStore ScheduleStore => new(Path, App);
        internal long Version => Assert.IsType<long>(Query("PRAGMA user_version"));

        internal ActorSqliteTargetedIntake Intake(ScheduleOptions options) => new(Path, App, TimeSpan.FromDays(1),
            retryPolicies: options.Retry is { } retry ? new Dictionary<string, ActorSqliteRetryPolicy> { [options.Target] = retry } : null);

        internal long Count(string table, bool exists = true) => Assert.IsType<long>(exists
            ? Query($"SELECT count(*) FROM {table}")
            : Query($"SELECT count(*) FROM sqlite_master WHERE name = '{table}'"));

        internal object? Query(string sql)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar();
        }

        public void Dispose() => ownedDirectory?.Delete(recursive: true);
    }
}
