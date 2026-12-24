using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Generated;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;
using Answer = DSharp.Generated.__DSharp_Union_3<DSharp.Generated.__DSharp_Record_1, DSharp.Generated.__DSharp_Record_2>;
using Reader = DSharp.Generated.__DSharp_Interface_0;
using Request = DSharp.Generated.__DSharp_Record_0;
using Executor = DSharp.Runtime.Sqlite.ActorSqliteTargetedExecutor<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Record_0, DSharp.Generated.__DSharp_Union_3<DSharp.Generated.__DSharp_Record_1, DSharp.Generated.__DSharp_Record_2>>;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteTargetedExecutionTests
{
    private const string App = "durable-generated";
    private const string Selected = "worker-default-v1";
    private const string ChildPath = "DSHARP_EXECUTION_RESTART_FILE";
    private const string ChildInvocation = "DSHARP_EXECUTION_RESTART_INVOCATION";
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GeneratedWorkAndItsBusinessAnswerSurviveAProcessRestart()
    {
        if (Environment.GetEnvironmentVariable(ChildPath) is { } childPath)
        {
            var childHost = await Ready(Open(childPath, new Clock()), new Provider());
            await using (childHost)
            {
                var id = Environment.GetEnvironmentVariable(ChildInvocation)!;
                var result = await childHost.Worker.TryRunAsync(id);
                Assert.Equal(ActorSqliteExecutionStatus.Exited, result.Status);
                Assert.Equal(ActorSqliteExitDisposition.Completed, result.Exit!.Disposition);
                Assert.Equal(1, childHost.Provider.Reads);
                Assert.Equal(1, childHost.Provider.AttemptReleases);
            }
            return;
        }

        using var file = new StoreFile();
        var application = await Ready(Open(file.Path, new Clock()), new Provider());
        string invocation;
        await using (application)
        {
            invocation = await Submit(application, "restart", -5);
            Assert.Equal(0, application.Provider.Reads);
            Assert.Equal("eligible", file.Value(invocation, "state"));
        }
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("vstest");
        start.ArgumentList.Add(typeof(ActorSqliteTargetedExecutionTests).Assembly.Location);
        start.ArgumentList.Add($"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteTargetedExecutionTests).FullName}.{nameof(GeneratedWorkAndItsBusinessAnswerSurviveAProcessRestart)}");
        start.Environment[ChildPath] = file.Path;
        start.Environment[ChildInvocation] = invocation;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException("The restarted SQLite actor did not complete.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, output);
        Assert.Equal("completed", file.Value(invocation, "state"));
        var lease = new ActorSqliteLease(invocation, (string)file.Value(invocation, "attempt_id")!,
            (string)file.Value(invocation, "token_id")!, (long)file.Value(invocation, "lease_until_utc_ticks")!);
        var exit = Assert.IsType<ActorSqliteAttemptExit>(Open(file.Path, new Clock()).OpenOwnership(Lease).ReadExit(lease));
        Assert.Equal(Selected, exit.Work.SelectedActorId);
        Assert.Equal("worker", exit.Work.RequestedActorId);
        Assert.Equal("{\"case\":\"Error\",\"value\":{\"reason\":\"declined\"}}"u8.ToArray(), CompletionBytes(exit, "Payload"));
        var resultContract = Property(application.Route, "Result")!;
        Assert.Equal(Assert.IsType<byte[]>(Property(Property(resultContract, "Metadata")!, "Bytes")), CompletionBytes(exit, "ContractMetadata"));
    }

    [Fact]
    public async Task ReplacedRegistryBlocksMissingAndIncompatibleRecipesWithoutFallback()
    {
        using var file = new StoreFile();
        var clock = new Clock();
        var initial = await Ready(Open(file.Path, clock), new Provider());
        string missing;
        string incompatible;
        await using (initial)
        {
            missing = await Submit(initial, "missing", 11);
            incompatible = await Submit(initial, "incompatible", 12);
            Assert.Equal(0, initial.Provider.Acquisitions);
        }
        await using (var different = await Ready(Open(file.Path, clock), new Provider(), "new-default"))
        {
            var result = await different.Worker.TryRunAsync(missing);
            Assert.Equal(ActorSqliteExecutionStatus.Blocked, result.Status);
            var block = Assert.IsType<ActorSqliteExecutionBlock>(result.Block);
            Assert.Equal("ImplementationUnavailable", Property(block, "Reason")!.ToString());
            Assert.False(await different.Worker.TryReleaseBlockAsync(missing, block.Id));
            Assert.Equal(0, different.Provider.Reads);
        }
        await using (var changed = await Ready(Open(file.Path, clock), new Provider(), inputField: "changed"))
        {
            var result = await changed.Worker.TryRunAsync(incompatible);
            Assert.Equal(ActorSqliteExecutionStatus.Blocked, result.Status);
            var block = Assert.IsType<ActorSqliteExecutionBlock>(result.Block);
            Assert.Equal("Incompatible", Property(block, "Reason")!.ToString());
            Assert.False(await changed.Worker.TryReleaseBlockAsync(incompatible, block.Id));
            Assert.Equal(0, changed.Provider.Acquisitions);
        }
        await using var compatible = await Ready(Open(file.Path, clock), new Provider { Read = value => Task.FromResult(value + 10) });
        foreach (var invocation in new[] { missing, incompatible })
        {
            var block = Assert.IsType<ActorSqliteExecutionBlock>(compatible.Worker.ReadBlock(invocation));
            Assert.Equal(Selected, block.Work.SelectedActorId);
            Assert.Equal("blocked", file.Value(invocation, "state"));
            Assert.False(await compatible.Worker.TryReleaseBlockAsync(invocation, "stale-block-id"));
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await compatible.Worker.TryRunAsync(invocation)).Status);
            Assert.True(await compatible.Worker.TryReleaseBlockAsync(invocation, block.Id));
            Assert.False(await compatible.Worker.TryReleaseBlockAsync(invocation, block.Id));
            Assert.Equal(Selected, (await compatible.Worker.TryRunAsync(invocation)).Exit!.Work.SelectedActorId);
            Assert.Null(compatible.Worker.ReadBlock(invocation));
        }
        Assert.Equal(2, compatible.Provider.Reads);
        Assert.Equal(2, compatible.Provider.AttemptReleases);
    }

    [Fact]
    public async Task KeepsMalformedAndFaultedWorkSeparateFromHealthyWorkAndReleasesEveryAcquisition()
    {
        using var file = new StoreFile();
        var faultEntered = Signal();
        var releaseFault = Signal();
        var provider = new Provider
        {
            Read = async value =>
            {
                if (value != 2) return value;
                faultEntered.TrySetResult();
                await releaseFault.Task.WaitAsync(Wait);
                throw new InvalidOperationException("private handler text");
            },
            FailReleaseFor = 2
        };
        var intake = Open(file.Path, new Clock());
        await using var app = await Ready(intake, provider);
        var malformedId = await Submit(app, "malformed", 1);
        var faultId = await Submit(app, "fault", 2);
        var healthyId = await Submit(app, "healthy", 7);
        file.DamagePayload(malformedId);
        var wrongStore = (Executor)Construct(typeof(Executor), app.Host, Open(file.Path, new Clock()), Lease);
        Assert.Equal(ActorSqliteExecutionStatus.HostUnavailable, (await wrongStore.TryRunAsync(healthyId)).Status);
        Assert.Equal("eligible", file.Value(healthyId, "state"));

        var malformed = (await app.Worker.TryRunAsync(malformedId)).Exit!;
        Assert.Equal(ActorSqliteExitDisposition.Failed, malformed.Disposition);
        FaultStage(Property(Property(malformed, "Fault")!, "Primary")!, "setup");
        Assert.Equal(0, provider.Acquisitions);

        var fault = app.Worker.TryRunAsync(faultId);
        try
        {
            await faultEntered.Task.WaitAsync(Wait);
            var healthy = (await app.Worker.TryRunAsync(healthyId).WaitAsync(Wait)).Exit!;
            Assert.Equal("{\"case\":\"Success\",\"value\":{\"code\":7}}"u8.ToArray(), CompletionBytes(healthy, "Payload"));
            Assert.Equal(ActorSqliteExitDisposition.Completed, healthy.Disposition);
            Assert.Equal(1, provider.AttemptReleases);
        }
        finally { releaseFault.TrySetResult(); }
        var failed = (await fault.WaitAsync(Wait)).Exit!;
        Assert.Equal(ActorSqliteExitDisposition.Failed, failed.Disposition);
        Assert.Null(Property(failed, "Completion"));
        var report = Property(failed, "Fault")!;
        FaultStage(Property(report, "Primary")!, "handle");
        FaultStage(Assert.Single((System.Collections.IEnumerable)Property(report, "Cleanup")!)!, "cleanup");
        Assert.Equal(2, provider.Acquisitions);
        Assert.Equal(2, provider.Reads);
        Assert.Equal(2, provider.AttemptReleases);
    }

    [Fact]
    public async Task StaleGeneratedHandleCleansUpAndCannotOverwriteItsReplacement()
    {
        using var file = new StoreFile();
        var clock = new Clock();
        var entered = Signal();
        var release = Signal();
        var reads = 0;
        var provider = new Provider
        {
            Read = async value =>
            {
                if (Interlocked.Increment(ref reads) != 1) return value + 1;
                entered.TrySetResult();
                await release.Task.WaitAsync(Wait);
                return value;
            }
        };
        var intake = Open(file.Path, clock);
        await using var app = await Ready(intake, provider);
        var id = await Submit(app, "takeover", 21);
        var old = app.Worker.TryRunAsync(id);
        Task? stopping = null;
        try
        {
            await entered.Task.WaitAsync(Wait);
            var owner = intake.OpenOwnership(Lease);
            var observed = Assert.IsType<ActorSqliteLease>(owner.ObserveRunning(id));
            clock.Set(observed.UntilUtcTicks);
            Assert.True(owner.RecoverExpired(observed, TimeSpan.Zero));
            var replacement = await app.Worker.TryRunAsync(id).WaitAsync(Wait);
            Assert.Equal("{\"case\":\"Success\",\"value\":{\"code\":22}}"u8.ToArray(), CompletionBytes(replacement.Exit!, "Payload"));
            Assert.Null(owner.ReadExit(observed));
            stopping = (Task)Call(app.Host, "StopAsync")!;
            Assert.False(stopping.IsCompleted);
            Assert.Equal(0, provider.HostReleases);
            Assert.Equal(ActorSqliteExecutionStatus.HostUnavailable, (await app.Worker.TryRunAsync(id)).Status);
        }
        finally { release.TrySetResult(); }
        Assert.Equal(ActorSqliteExecutionStatus.OwnershipLost, (await old.WaitAsync(Wait)).Status);
        await stopping!.WaitAsync(Wait);
        Assert.Equal(2, provider.Reads);
        Assert.Equal(2, provider.AttemptReleases);
        Assert.Equal(1, provider.HostReleases);
        Assert.Equal("completed", file.Value(id, "state"));
    }

    [Fact]
    public async Task AwaitedAdmissionUsesTheSamePinnedExecutor()
    {
        using var file = new StoreFile();
        var intake = Open(file.Path, new Clock());
        await using var app = await Ready(intake, new Provider());
        var parentId = await Submit(app, "parent", 1);
        var parent = Assert.IsType<ActorSqliteClaim>(intake.OpenOwnership(Lease).Claim(parentId));
        var lease = parent.Lease;
        var fence = Construct(CoreType("TargetedParentFence"), parentId, lease.AttemptId, lease.Token);
        var admitted = (InvocationReceipt)Call(app.Router, "AcceptAwaited", "child", app.Route, new Request(15), fence)!;
        var executed = await app.Worker.TryRunAsync(InvocationId(admitted));
        var exit = Assert.IsType<ActorSqliteAttemptExit>(executed.Exit);
        Assert.Equal(ActorSqliteExitDisposition.Completed, exit.Disposition);
        Assert.Equal("invoke", exit.Work.Operation);
        Assert.Equal(parentId, exit.Work.ParentInvocationId);
        Assert.Equal(lease.AttemptId, exit.Work.ParentAttemptId);
        Assert.Equal("{\"case\":\"Success\",\"value\":{\"code\":15}}"u8.ToArray(), CompletionBytes(exit, "Payload"));
    }

    [Fact]
    public async Task CommitsScalarAndUnitAnswersThroughTheOwnedExecutionPath()
    {
        using var file = new StoreFile();
        var clock = new Clock();
        var unit = Static(Contract<__DSharp_Unit>(), "Unit").Invoke(null, ["unit"])!;
        var scalar = Static(Contract<int>(), "Scalar").Invoke(null, ["int", false])!;
        await Check("scalar", scalar, 42, "42"u8.ToArray());
        await Check<__DSharp_Unit>("empty", unit, default, "{}"u8.ToArray());

        async Task Check<T>(string key, object output, T answer, byte[] payload)
        {
            var intake = Open(file.Path, clock);
            var resource = new Provider();
            var route = CreateRoute<__DSharp_Unit, T>(key, key, key, unit, output);
            var router = CreateRouter<__DSharp_Unit, T>(route, intake);
            var host = await StartHost<__DSharp_Unit, T>(resource, router, supplied =>
                CreateDeclaration<__DSharp_Unit, T>(supplied, key, "Reader", false, static (_, _) => new object(), (_, _) => Task.FromResult(answer)));
            try
            {
                var dispatcher = (IActorDispatcher)Call(router, "ForSubmission", key, route)!;
                var receipt = await dispatcher.Dispatch(new ActorRoute<__DSharp_Unit, T>(key), default);
                var executor = (ActorSqliteTargetedExecutor<Reader, __DSharp_Unit, T>)Construct(
                    typeof(ActorSqliteTargetedExecutor<Reader, __DSharp_Unit, T>), host, intake, Lease);
                var exit = Assert.IsType<ActorSqliteAttemptExit>((await executor.TryRunAsync(InvocationId(receipt))).Exit);
                Assert.Equal(ActorSqliteExitDisposition.Completed, exit.Disposition);
                Assert.Equal(payload, CompletionBytes(exit, "Payload"));
            }
            finally { await (Task)Call(host, "StopAsync")!; }
        }
    }

    private static async Task<ReadyHost> Ready(ActorSqliteTargetedIntake intake, Provider provider,
        string implementation = Selected, string inputField = "number")
    {
        var input = Schema(inputField, "Integer");
        var success = Schema("code", "Integer");
        var error = Schema("reason", "String");
        var inputFactory = Static(Contract<Request>(), "InputRecord");
        var read = DelegateFor(inputFactory.GetParameters()[3].ParameterType,
            (_, args) => new Request((int)Call(args[0]!, "ValueAt", 0)!));
        var inputContract = Invoke(inputFactory, null, "input", input, (Func<Request, object?[]>)(message => [message.number]), read)!;
        var resultFactory = Static(Contract<Answer>(), "Result");
        var project = DelegateFor(resultFactory.GetParameters()[3].ParameterType, (result, args) =>
        {
            var answer = (Answer)args[0]!;
            var isSuccess = answer.__dsharp_tag == 0;
            var stored = isSuccess ? Record(success, answer.__dsharp_case_0_item_0.code) : Record(error, answer.__dsharp_case_1_item_0.reason);
            return Construct(result, isSuccess, stored);
        });
        var resultContract = Invoke(resultFactory, null, "answer", success, error, project)!;
        var route = CreateRoute<Request, Answer>("DurableGenerated.Worker", "worker", implementation, inputContract, resultContract);
        var router = CreateRouter<Request, Answer>(route, intake);
        var host = await StartHost<Request, Answer>(provider, router, current =>
        {
            var config = new __DSharp_Hosting.ApplicationConfig();
            DurableGenerated.configure(config, current);
            var generated = config.GetDeclaration<Reader, Request, Answer>();
            var recipe = generated.Recipe;
            var declaration = CreateDeclaration(generated.Provider, recipe.Target, recipe.ResourceInterface, recipe.RequiresDispatcher,
                recipe.CreateActor, recipe.InvokeHandle);
            var acquireProperty = declaration.GetType().GetProperty("AcquireAttemptResource", Instance)!;
            acquireProperty.SetValue(declaration, DelegateFor(acquireProperty.PropertyType, (_, args) =>
            {
                var shared = (Provider)args[0]!;
                var scope = args[1]!;
                var acquire = scope.GetType().GetMethod("AcquireAsync", Instance)!.MakeGenericMethod(typeof(Reader));
                return Invoke(acquire, scope, (Func<CancellationToken, ValueTask<Reader>>)(_ => ValueTask.FromResult<Reader>(new ScopedReader(shared))),
                    (Func<Reader, ValueTask>)(reader => ((ScopedReader)reader).Release()), args[2]);
            }));
            return declaration;
        });
        return new(host, provider, router, route, (Executor)Construct(typeof(Executor), host, intake, Lease));
    }

    // Keep the SQLite harness on the same internal boundary as the existing provider tests.
    private const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    private static Type CoreType(string name) => typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;
    private static Type Contract<T>() => CoreType("TargetedJsonContract`1").MakeGenericType(typeof(T));
    private static MethodInfo Static(Type type, string name) => type.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!;
    private static object Construct(Type type, params object?[] args) => Activator.CreateInstance(type, Instance, null, args, null)!;
    private static object? Property(object instance, string name) => instance.GetType().GetProperty(name, Instance)!.GetValue(instance);
    private static object? Call(object instance, string method, params object?[] args) =>
        Invoke(instance.GetType().GetMethod(method, Instance)!, instance, args);

    private static object? Invoke(MethodInfo method, object? instance, params object?[] args)
    {
        try { return method.Invoke(instance, args); }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private static Delegate DelegateFor(Type signature, Func<Type, object?[], object?> call)
    {
        var invoke = signature.GetMethod("Invoke")!;
        var parameters = invoke.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType, parameter.Name)).ToArray();
        var arguments = Expression.NewArrayInit(typeof(object), parameters.Select(parameter => Expression.Convert(parameter, typeof(object))));
        var body = Expression.Invoke(Expression.Constant(call), Expression.Constant(invoke.ReturnType, typeof(Type)), arguments);
        return Expression.Lambda(signature, Expression.Convert(body, invoke.ReturnType), parameters).Compile();
    }

    private static object Schema(string? name = null, string? kind = null)
    {
        var field = CoreType("JsonRecordField");
        var fields = Array.CreateInstance(field, name is null ? 0 : 1);
        if (name is not null) fields.SetValue(Construct(field, name, Enum.Parse(CoreType("JsonRecordFieldKind"), kind!), false, null, null), 0);
        return Construct(CoreType("JsonScalarRecordSchema"), fields);
    }

    private static object Record(object schema, object value) => Invoke(Static(CoreType("JsonScalarRecord"), "Create"), null,
        schema, new[] { value }, new[] { true })!;

    private static object CreateRoute<TMessage, TResult>(string local, string target, string implementation, object input, object result) =>
        Construct(CoreType("TargetedIntakeRoute`2").MakeGenericType(typeof(TMessage), typeof(TResult)), local, target, implementation, input, result);

    private static object CreateRouter<TMessage, TResult>(object route, ActorSqliteTargetedIntake store) =>
        Construct(CoreType("CheckedTargetedDispatcher`2").MakeGenericType(typeof(TMessage), typeof(TResult)), App, route, store);

    private static object CreateDeclaration<TMessage, TResult>(object provider, string target, string resource, bool usesDispatcher,
        Func<Reader, object?, object> create, Func<object, TMessage, Task<TResult>> handle) =>
        Construct(CoreType("CheckedHostDeclaration`3").MakeGenericType(typeof(Reader), typeof(TMessage), typeof(TResult)),
            target, resource, provider, usesDispatcher, create, handle);

    private static async Task<object> StartHost<TMessage, TResult>(Provider provider, object dispatcher, Func<Provider, object> declare)
    {
        var host = Construct(CoreType("CheckedApplicationHost`3").MakeGenericType(typeof(Reader), typeof(TMessage), typeof(TResult)));
        var start = host.GetType().GetMethod("StartAsync", Instance)!.MakeGenericMethod(typeof(Provider));
        var parameters = start.GetParameters();
        var configure = DelegateFor(parameters[1].ParameterType, (_, args) => declare((Provider)args[0]!));
        var open = DelegateFor(parameters[5].ParameterType, (result, args) =>
        {
            var supplied = (Provider)args[0]!;
            var opened = Construct(CoreType("OpenedHostProvider`1").MakeGenericType(typeof(Reader)), supplied, (Func<ValueTask>)supplied.Release);
            return Construct(result, opened);
        });
        var pending = (Task)Invoke(start, host, provider, configure, CreateSettings(), "default", Array.Empty<KeyValuePair<string, string>>(),
            open, CancellationToken.None, dispatcher)!;
        await pending;
        Assert.Null(Property(pending, "Result"));
        return host;
    }

    private static object CreateSettings()
    {
        var constructor = CoreType("ConfigurationRegistration").GetConstructors(Instance).Single();
        var parameters = constructor.GetParameters();
        var profile = parameters[1].ParameterType.GetGenericArguments().Single();
        var profiles = Array.CreateInstance(profile, 1);
        profiles.SetValue(Construct(profile, "default", null), 0);
        var bindings = Array.CreateInstance(parameters[2].ParameterType.GetGenericArguments().Single(), 0);
        var settings = Expression.New(constructor, Expression.Constant(Schema()),
            Expression.Convert(Expression.Constant(profiles), parameters[1].ParameterType),
            Expression.Convert(Expression.Constant(bindings), parameters[2].ParameterType),
            Expression.Default(parameters[3].ParameterType),
            Expression.Convert(Expression.Constant((ReadOnlyMemory<byte>)"{}"u8.ToArray()), typeof(ReadOnlyMemory<byte>?)),
            Expression.Default(parameters[5].ParameterType));
        return Expression.Lambda<Func<object>>(settings).Compile()();
    }

    private static async Task<string> Submit(ReadyHost app, string submission, int number)
    {
        var dispatcher = (IActorDispatcher)Call(app.Router, "ForSubmission", submission, app.Route)!;
        return InvocationId(await DurableGenerated.submit(dispatcher, new Request(number)));
    }

    private static string InvocationId(InvocationReceipt receipt) => ((Guid)Property(receipt, "InvocationId")!).ToString("D");

    private static byte[] CompletionBytes(ActorSqliteAttemptExit exit, string member) =>
        Assert.IsType<byte[]>(Property(Property(exit, "Completion")!, member));

    private static void FaultStage(object observation, string classification)
    {
        Assert.Equal(classification, Property(observation, "Classification"));
        Assert.Empty(Assert.IsType<byte[]>(Property(observation, "Diagnostic")));
        Assert.Empty(Assert.IsType<byte[]>(Property(observation, "Metadata")));
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static ActorSqliteTargetedIntake Open(string path, Clock clock) => new(path, App, TimeSpan.FromDays(1), clock);

    private sealed record ReadyHost(object Host, Provider Provider, object Router, object Route, Executor Worker) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await (Task)Call(Host, "StopAsync")!;
    }

    private sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>, Reader
    {
        internal Func<int, Task<int>> Read { get; init; } = Task.FromResult;
        internal int? FailReleaseFor { get; init; }
        internal int Acquisitions;
        internal int Reads;
        internal int AttemptReleases;
        internal int HostReleases;
        public Task<int> __dsharp_method_read(int value) => throw new InvalidOperationException("A shared provider entered Handle directly.");
        internal ValueTask Release() { Interlocked.Increment(ref HostReleases); return ValueTask.CompletedTask; }
    }

    private sealed class ScopedReader : Reader
    {
        private readonly Provider owner;
        private int? observed;

        public ScopedReader(Provider owner)
        {
            this.owner = owner;
            Interlocked.Increment(ref owner.Acquisitions);
        }

        public Task<int> __dsharp_method_read(int value)
        {
            if (observed.HasValue) throw new InvalidOperationException("The scoped reader was reused.");
            observed = value;
            Interlocked.Increment(ref owner.Reads);
            return owner.Read(value);
        }

        internal ValueTask Release()
        {
            Interlocked.Increment(ref owner.AttemptReleases);
            return owner.FailReleaseFor.HasValue && owner.FailReleaseFor == observed
                ? ValueTask.FromException(new IOException("private cleanup text")) : ValueTask.CompletedTask;
        }
    }

    private sealed class Clock : TimeProvider
    {
        private long ticks = Start.UtcTicks;
        internal void Set(long value) => Interlocked.Exchange(ref ticks, value);
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
    }

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("ds-exec-");
        internal string Path => System.IO.Path.Combine(directory.FullName, "actors.db");
        internal StoreFile() => ActorSqliteDatabase.OpenAndBind(Path, App).Dispose();

        internal object? Value(string invocation, string column)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT {column} FROM actor_invocation_lifecycle WHERE invocation_id = $invocation";
            command.Parameters.AddWithValue("$invocation", invocation);
            return command.ExecuteScalar();
        }

        internal void DamagePayload(string invocation)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Path, App);
            using var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE actor_submissions SET payload = $malformed WHERE submission_id =
                    (SELECT submission_id FROM actor_invocations WHERE invocation_id = $invocation)
                """;
            command.Parameters.AddWithValue("$invocation", invocation);
            command.Parameters.AddWithValue("$malformed", "{\"number\":\"private payload\"}"u8.ToArray());
            Assert.Equal(1, command.ExecuteNonQuery());
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
