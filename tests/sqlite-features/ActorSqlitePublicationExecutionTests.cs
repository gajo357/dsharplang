using System.Linq.Expressions;
using System.Reflection;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using DSharp.SpecializedExecutionFixture;
using Xunit;
using Answer = DSharp.SpecializedExecutionFixture.__DSharp_Union_1<int, string>;
using Reader = DSharp.SpecializedExecutionFixture.__DSharp_Interface_0;
using Request = DSharp.SpecializedExecutionFixture.__DSharp_Record_0;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqlitePublicationExecutionTests
{
    private const string App = "publication-execution";
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);
    private static readonly MessageContract<Request> Message = new(SpecializedGenerated.__DSharp_Startup.Message);

    [Fact]
    public async Task ReopenedGeneratedPinsRunIndependentlyAndNeverCrossSourceOwnership()
    {
        using var file = new StoreFile();
        string publication, targeted;
        await using (var initial = await Start(file))
        {
            publication = await initial.Publish("peer-deliveries", 9);
            targeted = await initial.Submit("targeted", 7);
            Assert.Empty(initial.Provider.Reads);
        }

        await using var reopened = await Start(file, reverse: true);
        reopened.Provider.Read = request => request == 9 && reopened.Provider.Reads.Count == 1
            ? Task.FromException<int>(new IOException("private handler fault"))
            : Task.FromResult(request);

        var ids = reopened.Store.ExpandPendingPublications(2).Select(id => id.ToString("D")).ToArray();
        Assert.Equal(2, ids.Length);
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await reopened.Worker.TryRunAsync(targeted)).Status);
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await reopened.Targeted.TryRunAsync(ids[0])).Status);

        var failure = AssertExit(await reopened.Worker.TryRunAsync(ids[0]), ActorSqliteExitDisposition.Failed);
        var normal = AssertExit(await reopened.Worker.TryRunAsync(ids[1]), ActorSqliteExitDisposition.Completed);
        Assert.All(new[] { failure, normal }, exit =>
        {
            Assert.Equal("first-id", exit.Work.SelectedActorId);
            Assert.Equal(publication, exit.Work.PublicationId);
            Assert.Null(exit.Work.ParentInvocationId);
            Assert.Null(exit.Work.ParentAttemptId);
        });
        Assert.NotEqual(failure.Work.SubscriptionId, normal.Work.SubscriptionId);
        Assert.NotNull(Member(failure, "Fault"));
        Assert.Equal("{\"case\":\"Success\",\"value\":{\"code\":9}}"u8.ToArray(), Payload(normal));
        Assert.Equal([9, 9], reopened.Provider.Reads);
        Assert.Equal(0, reopened.Provider.PredicateVisits);
        Assert.Equal(2, reopened.Provider.Releases);
        Assert.Equal(publication, await reopened.Publish("peer-deliveries", 9));
        Assert.Equal(0, reopened.Provider.PredicateVisits);
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await reopened.Worker.TryRunAsync(ids[0])).Status);

        var business = await reopened.Publish("business-error", 1);
        var delivery = reopened.Store.ExpandPendingPublications(1).Single().ToString("D");
        var businessExit = AssertExit(await reopened.Worker.TryRunAsync(delivery), ActorSqliteExitDisposition.Completed);
        Assert.Equal(business, businessExit.Work.PublicationId);
        Assert.Equal("second-id", businessExit.Work.SelectedActorId);
        Assert.Equal("{\"case\":\"Error\",\"value\":{\"reason\":\"declined\"}}"u8.ToArray(), Payload(businessExit));
    }

    [Fact]
    public async Task OnlyCompatiblePublicationCodeCanReleaseTheExactSourceBlock()
    {
        using var file = new StoreFile();
        string missing, incompatible;
        await using (var initial = await Start(file))
        {
            await initial.Publish("missing-pin", 9);
            missing = initial.Store.ExpandPendingPublications(1).Single().ToString("D");
            incompatible = initial.Store.ExpandPendingPublications(1).Single().ToString("D");
        }

        ActorSqliteExecutionBlock missingBlock;
        await using (var removed = await Start(file, omitFirst: true))
        {
            missingBlock = await AssertBlock(removed, missing, "ImplementationUnavailable");
            Assert.False(await removed.Worker.TryReleaseBlockAsync(missing, missingBlock.Id));
        }
        ActorSqliteExecutionBlock incompatibleBlock;
        await using (var changed = await Start(file, inputIdentity: "request-v2"))
        {
            incompatibleBlock = await AssertBlock(changed, incompatible, "Incompatible");
            Assert.False(await changed.Worker.TryReleaseBlockAsync(incompatible, incompatibleBlock.Id));
        }

        await using var restored = await Start(file, reverse: true);
        Assert.Null(restored.Targeted.ReadBlock(missing));
        Assert.False(await restored.Targeted.TryReleaseBlockAsync(missing, missingBlock.Id));
        Assert.False(restored.Store.OpenOwnership(Lease).ReleaseBlock(missingBlock));
        Assert.False(await restored.Worker.TryReleaseBlockAsync(missing, incompatibleBlock.Id));
        Assert.True(await restored.Worker.TryReleaseBlockAsync(missing, missingBlock.Id));
        Assert.False(await restored.Worker.TryReleaseBlockAsync(missing, missingBlock.Id));
        Assert.True(await restored.Worker.TryReleaseBlockAsync(incompatible, incompatibleBlock.Id));
        AssertExit(await restored.Worker.TryRunAsync(missing), ActorSqliteExitDisposition.Completed);
        AssertExit(await restored.Worker.TryRunAsync(incompatible), ActorSqliteExitDisposition.Completed);
        Assert.Equal([9, 9], restored.Provider.Reads);
        Assert.Equal(0, restored.Provider.PredicateVisits);
    }

    [Fact]
    public async Task ExpiredGeneratedAttemptCannotReplaceTheSuccessorsExit()
    {
        using var file = new StoreFile();
        await using var old = await Start(file);
        await using var next = await Start(file);
        await old.Publish("stale-delivery", 9);
        var delivery = old.Store.ExpandPendingPublications(1).Single().ToString("D");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        old.Provider.Read = _ =>
        {
            started.TrySetResult();
            return release.Task;
        };
        var stale = old.Worker.TryRunAsync(delivery);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var ownership = next.Store.OpenPublicationOwnership(Lease);
            var observed = Assert.IsType<ActorSqliteLease>(ownership.ObserveRunning(delivery));
            file.Clock.Now = new DateTimeOffset(observed.UntilUtcTicks, TimeSpan.Zero);
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await next.Worker.TryRunAsync(delivery)).Status);
            Assert.True(ownership.RecoverExpired(observed, TimeSpan.Zero));
            next.Provider.Read = _ => Task.FromResult(12);
            var retained = AssertExit(await next.Worker.TryRunAsync(delivery), ActorSqliteExitDisposition.Completed);
            Assert.Equal("{\"case\":\"Success\",\"value\":{\"code\":12}}"u8.ToArray(), Payload(retained));
            Assert.Null(ownership.ReadExit(observed));
        }
        finally
        {
            release.TrySetResult(99);
            await stale;
        }
        Assert.Equal(ActorSqliteExecutionStatus.OwnershipLost, (await stale).Status);
        Assert.Equal(1, old.Provider.Releases);
        Assert.Equal(1, next.Provider.Releases);
    }

    private static async Task<ActorSqliteExecutionBlock> AssertBlock(ReadyHost host, string id, string reason)
    {
        var attempt = await host.Worker.TryRunAsync(id);
        Assert.Equal(ActorSqliteExecutionStatus.Blocked, attempt.Status);
        var block = Assert.IsType<ActorSqliteExecutionBlock>(attempt.Block);
        Assert.Equal(reason, block.Reason.ToString());
        Assert.Equal("first-id", block.Work.SelectedActorId);
        Assert.Equal(block.Id, host.Worker.ReadBlock(id)?.Id);
        Assert.Empty(host.Provider.Reads);
        Assert.Equal(0, host.Provider.PredicateVisits);
        return block;
    }

    private static ActorSqliteAttemptExit AssertExit(ActorSqliteExecutionResult result, ActorSqliteExitDisposition disposition)
    {
        Assert.Equal(ActorSqliteExecutionStatus.Exited, result.Status);
        var exit = Assert.IsType<ActorSqliteAttemptExit>(result.Exit);
        Assert.Equal(disposition, exit.Disposition);
        return exit;
    }

    private static byte[] Payload(ActorSqliteAttemptExit exit) => Assert.IsType<byte[]>(Member(Member(exit, "Completion")!, "Payload"));

    // Generated fixtures and tests use the existing SQLite reflection boundary for core internals.
    private static async Task<ReadyHost> Start(StoreFile file, bool reverse = false, bool omitFirst = false, string inputIdentity = "request-v1")
    {
        var store = new ActorSqliteTargetedIntake(file.Path, App, TimeSpan.FromDays(1), file.Clock);
        var input = Core("TargetedJsonContract`1", typeof(Request)).GetMethod("InputRecord", Static)!;
        var materialize = Adapt(input.GetParameters()[3].ParameterType,
            (_, args) => new Request((int)Call(args[0]!, "ValueAt", 0)!));
        var inputContract = input.Invoke(null,
            [inputIdentity, Schema("amount", "Integer"), (Func<Request, object?[]>)(request => [request.amount]), materialize]);
        var result = Core("TargetedJsonContract`1", typeof(Answer)).GetMethod("Result", Static)!;
        var success = Schema("code", "Integer");
        var error = Schema("reason", "String");
        var project = Adapt(result.GetParameters()[3].ParameterType, (type, args) =>
        {
            var answer = (Answer)args[0]!;
            var succeeded = answer.__dsharp_tag == 0;
            var payload = succeeded ? Record(success, answer.__dsharp_case_0_item_0) : Record(error, answer.__dsharp_case_1_item_0);
            return New(type, succeeded, payload);
        });
        var resultContract = result.Invoke(null, ["result-v1", success, error, project]);
        var provider = new Provider();
        var config = new __DSharp_Hosting.ApplicationConfig();
        SpecializedGenerated.configure(config, provider);
        var recipe = config.GetDeclaration<Reader, Request, Answer>().Recipe;
        var specs = recipe.Specializations.Skip(omitFirst ? 1 : 0).ToArray();
        var ids = specs.ToDictionary(spec => spec.ActorType, spec => spec.Actor.EndsWith(".First", StringComparison.Ordinal) ? "first-id" : "second-id");
        if (reverse) Array.Reverse(specs);
        var route = New(Core("TargetedIntakeRoute`2", typeof(Request), typeof(Answer)), recipe.Target, "target-id", "fallback-id", inputContract, resultContract);
        var router = New(Core("CheckedTargetedDispatcher`2", typeof(Request), typeof(Answer)), App, route, store, ids);
        var declaration = New(Core("CheckedHostDeclaration`3", typeof(Reader), typeof(Request), typeof(Answer)),
            recipe.Target, recipe.ResourceInterface, provider, recipe.RequiresDispatcher, recipe.CreateActor, recipe.InvokeHandle);
        Set(declaration, "DefaultActorType", recipe.ActorType);
        var candidates = Array.CreateInstance(Core("CheckedHostSpecialization"), specs.Length);
        for (var index = 0; index < specs.Length; index++)
        {
            var spec = specs[index];
            var metadata = New(Core("CheckedHostSpecialization"), spec.Actor, spec.ActorType, spec.ResourceTypes);
            Set(metadata, "CanHandle", (Func<Request, bool>)(request =>
            {
                provider.PredicateVisits++;
                return ((Func<Request, bool>)spec.CanHandle)(request);
            }));
            Set(metadata, "CreateActor", spec.CreateActor);
            Set(metadata, "InvokeHandle", spec.InvokeHandle);
            Set(metadata, "RequiresDispatcher", spec.RequiresDispatcher);
            candidates.SetValue(metadata, index);
        }
        Set(declaration, "Specializations", candidates);
        var subscription = Core("CheckedHostSubscription");
        var subscriptions = Array.CreateInstance(subscription, 2);
        subscriptions.SetValue(New(subscription, "audit", recipe.Target, typeof(Request)), 0);
        subscriptions.SetValue(New(subscription, "billing", recipe.Target, typeof(Request)), 1);
        Set(declaration, "Subscriptions", subscriptions);
        Set(declaration, "SubscriptionInput", inputContract!);
        var acquire = declaration.GetType().GetProperty("AcquireAttemptResource", Instance)!;
        acquire.SetValue(declaration, Adapt(acquire.PropertyType, (_, args) =>
        {
            var scope = args[1]!;
            var open = scope.GetType().GetMethod("AcquireAsync", Instance)!.MakeGenericMethod(typeof(Reader));
            return open.Invoke(scope, [(Func<CancellationToken, ValueTask<Reader>>)(_ =>
                ValueTask.FromResult<Reader>(new ScopedReader(provider))),
                (Func<Reader, ValueTask>)(reader => ((ScopedReader)reader).Release()), args[2]]);
        }));
        var host = New(Core("CheckedApplicationHost`3", typeof(Reader), typeof(Request), typeof(Answer)));
        var start = host.GetType().GetMethod("StartAsync", Instance)!.MakeGenericMethod(typeof(Provider));
        var parameters = start.GetParameters();
        var task = (Task)start.Invoke(host, [provider, Adapt(parameters[1].ParameterType, (_, _) => declaration), Settings(), "default",
            Array.Empty<KeyValuePair<string, string>>(), Adapt(parameters[5].ParameterType, (returnType, _) =>
                New(returnType, New(Core("OpenedHostProvider`1", typeof(Reader)), provider, (Func<ValueTask>)(() => ValueTask.CompletedTask)))),
            CancellationToken.None, router])!;
        await task;
        Assert.Null(Member(task, "Result"));
        return new(host, provider, router, route, inputContract!, store,
            (ActorSqlitePublicationExecutor<Reader>)New(typeof(ActorSqlitePublicationExecutor<Reader>), host, store, Lease),
            (ActorSqliteTargetedExecutor<Reader>)New(typeof(ActorSqliteTargetedExecutor<Reader>), host, store, Lease));
    }

    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static Type Core(string name, params Type[] args)
    {
        var type = typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;
        return args.Length == 0 ? type : type.MakeGenericType(args);
    }
    private static object New(Type type, params object?[] args) => Activator.CreateInstance(type, Instance, null, args, null)!;
    private static object? Member(object owner, string name) => owner.GetType().GetProperty(name, Instance)!.GetValue(owner);
    private static void Set(object owner, string name, object value) => owner.GetType().GetProperty(name, Instance)!.SetValue(owner, value);
    private static object? Call(object owner, string name, params object?[] args) => owner.GetType().GetMethod(name, Instance)!.Invoke(owner, args);
    private static Delegate Adapt(Type type, Func<Type, object?[], object?> body)
    {
        var invoke = type.GetMethod("Invoke")!;
        var parameters = invoke.GetParameters().Select(p => Expression.Parameter(p.ParameterType, p.Name)).ToArray();
        var args = Expression.NewArrayInit(typeof(object), parameters.Select(p => Expression.Convert(p, typeof(object))));
        var result = Expression.Invoke(Expression.Constant(body), Expression.Constant(invoke.ReturnType, typeof(Type)), args);
        return Expression.Lambda(type, Expression.Convert(result, invoke.ReturnType), parameters).Compile();
    }
    private static object Schema(string? name = null, string? kind = null)
    {
        var field = Core("JsonRecordField");
        var list = Array.CreateInstance(field, name is null ? 0 : 1);
        if (name is not null) list.SetValue(New(field, name, Enum.Parse(Core("JsonRecordFieldKind"), kind!), false, null, null), 0);
        return New(Core("JsonScalarRecordSchema"), list);
    }
    private static object Record(object schema, object value) => Core("JsonScalarRecord").GetMethod("Create", Static)!.Invoke(null,
        [schema, new[] { value }, new[] { true }])!;
    private static object Settings()
    {
        var ctor = Core("ConfigurationRegistration").GetConstructors(Instance).Single();
        var parameters = ctor.GetParameters();
        var profile = parameters[1].ParameterType.GetGenericArguments().Single();
        var profiles = Array.CreateInstance(profile, 1);
        profiles.SetValue(New(profile, "default", null), 0);
        var bindings = Array.CreateInstance(parameters[2].ParameterType.GetGenericArguments().Single(), 0);
        var settings = Expression.New(ctor, Expression.Constant(Schema()),
            Expression.Convert(Expression.Constant(profiles), parameters[1].ParameterType),
            Expression.Convert(Expression.Constant(bindings), parameters[2].ParameterType),
            Expression.Default(parameters[3].ParameterType),
            Expression.Convert(Expression.Constant((ReadOnlyMemory<byte>)"{}"u8.ToArray()), parameters[4].ParameterType),
            Expression.Default(parameters[5].ParameterType));
        return Expression.Lambda<Func<object>>(settings).Compile()();
    }

    private sealed record ReadyHost(object Binding, Provider Provider, object Router, object Route, object Input,
        ActorSqliteTargetedIntake Store, ActorSqlitePublicationExecutor<Reader> Worker, ActorSqliteTargetedExecutor<Reader> Targeted) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await (Task)Call(Binding, "StopAsync")!;

        internal async Task<string> Publish(string id, int amount)
        {
            var dispatcher = (IActorDispatcher)Router.GetType().GetMethod("ForPublicationSubmission", Instance)!
                .MakeGenericMethod(typeof(Request)).Invoke(Router, [id, Message, Input])!;
            return Assert.IsType<Guid>(Member(await dispatcher.Publish(Message, new Request(amount)), "PublicationId")).ToString("D");
        }

        internal async Task<string> Submit(string id, int amount)
        {
            var dispatcher = (IActorDispatcher)Call(Router, "ForSubmission", id, Route)!;
            return Assert.IsType<Guid>(Member(await SpecializedGenerated.submit(dispatcher, new Request(amount)), "InvocationId")).ToString("D");
        }
    }

    private sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>, Reader
    {
        internal int PredicateVisits;
        internal int Releases;
        internal List<int> Reads { get; } = [];
        internal Func<int, Task<int>> Read { get; set; } = value => Task.FromResult(value);
        public Task<int> __dsharp_method_read(int value) => throw new InvalidOperationException("Use the attempt resource.");
    }

    private sealed class ScopedReader(Provider provider) : Reader
    {
        public Task<int> __dsharp_method_read(int value)
        {
            provider.Reads.Add(value);
            return provider.Read(value);
        }

        internal ValueTask Release()
        {
            provider.Releases++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ManualClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 12, 24, 15, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-pub-exec-");
        internal string Path => System.IO.Path.Combine(directory.FullName, "actors.db");
        internal ManualClock Clock { get; } = new();
        internal StoreFile() => ActorSqliteDatabase.OpenAndBind(Path, App).Dispose();
        public void Dispose() => directory.Delete(recursive: true);
    }
}
