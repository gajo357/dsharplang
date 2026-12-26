using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using DSharp.MultipleTargetsExecutionFixture;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;
using Reader = DSharp.MultipleTargetsExecutionFixture.__DSharp_Interface_0;
using Request = DSharp.MultipleTargetsExecutionFixture.__DSharp_Record_0;
using Unit = DSharp.MultipleTargetsExecutionFixture.__DSharp_Unit;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteMultipleTargetedExecutionTests
{
    private const string App = "multiple-target-execution";
    private const string Read = "MultipleTargets.Read";
    private const string Describe = "MultipleTargets.Describe";
    private const string SharedImplementation = "shared-implementation";
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task AReopenedHostExecutesDistinctTypedTargetsAndKeepsTheirPins()
    {
        using var file = new StoreFile();
        string read;
        string describe;
        await using (var original = await Start(file.Path))
        {
            read = await original.SubmitRead("read");
            describe = await original.SubmitDescribe("describe", 12);
            Assert.Equal(1, original.Provider.PredicateVisits);
            Assert.Empty(original.Provider.Reads);
        }

        await using var reopened = await Start(file.Path, reverse: true);
        await CheckResult(reopened.Worker, read, "read", "7");
        await CheckResult(reopened.Worker, describe, "describe", "\"first\"");
        Assert.Equal([7, 12], reopened.Provider.Reads);
        Assert.Equal(0, reopened.Provider.PredicateVisits);
        Assert.Equal(2, reopened.Provider.Acquisitions);
        Assert.Equal(2, reopened.Provider.Releases);
    }

    [Fact]
    public async Task ARemovedTargetBlocksEvenWhenAnotherRouteHasTheSameImplementationId()
    {
        using var file = new StoreFile();
        string read;
        string describe;
        await using (var original = await Start(file.Path))
        {
            read = await original.SubmitRead("read");
            describe = await original.SubmitDescribe("describe", 12);
        }

        ActorSqliteExecutionBlock block;
        await using (var partial = await Start(file.Path, readOnly: true))
        {
            var otherIntake = new ActorSqliteTargetedIntake(file.Path, App, TimeSpan.FromDays(1));
            var wrongStore = (ActorSqliteTargetedExecutor<Reader>)New(typeof(ActorSqliteTargetedExecutor<Reader>),
                partial.Host, otherIntake, Lease);
            Assert.Equal(ActorSqliteExecutionStatus.HostUnavailable, (await wrongStore.TryRunAsync(read)).Status);

            var blocked = await partial.Worker.TryRunAsync(describe);
            Assert.Equal(ActorSqliteExecutionStatus.Blocked, blocked.Status);
            block = Assert.IsType<ActorSqliteExecutionBlock>(blocked.Block);
            Assert.Equal("ImplementationUnavailable", Member(block, "Reason")!.ToString());
            Assert.Equal("describe", block.Work.RequestedActorId);
            Assert.Equal(SharedImplementation, block.Work.SelectedActorId);
            Assert.Empty(partial.Provider.Reads);
            Assert.False(await partial.Worker.TryReleaseBlockAsync(describe, block.Id));
            await CheckResult(partial.Worker, read, "read", "7");
            Assert.Equal([7], partial.Provider.Reads);
        }

        await using var restored = await Start(file.Path, reverse: true);
        Assert.True(await restored.Worker.TryReleaseBlockAsync(describe, block.Id));
        Assert.False(await restored.Worker.TryReleaseBlockAsync(describe, block.Id));
        await CheckResult(restored.Worker, describe, "describe", "\"first\"");
        Assert.Equal([12], restored.Provider.Reads);
        Assert.Equal(0, restored.Provider.PredicateVisits);
    }

    private static async Task CheckResult(ActorSqliteTargetedExecutor<Reader> worker, string invocation,
        string target, string expectedPayload)
    {
        var result = await worker.TryRunAsync(invocation);
        Assert.Equal(ActorSqliteExecutionStatus.Exited, result.Status);
        var exit = Assert.IsType<ActorSqliteAttemptExit>(result.Exit);
        Assert.Equal(ActorSqliteExitDisposition.Completed, exit.Disposition);
        Assert.Equal(target, exit.Work.RequestedActorId);
        Assert.Equal(SharedImplementation, exit.Work.SelectedActorId);
        Assert.Equal(expectedPayload, Encoding.UTF8.GetString(Assert.IsType<byte[]>(Member(Member(exit, "Completion")!, "Payload"))));
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await worker.TryRunAsync(invocation)).Status);
    }

    // Use the existing SQLite test boundary for internal core runtime types.
    private static async Task<ReadyHost> Start(string path, bool reverse = false, bool readOnly = false)
    {
        var intake = new ActorSqliteTargetedIntake(path, App, TimeSpan.FromDays(1));
        var provider = new Provider();
        var config = new __DSharp_Hosting.ApplicationConfig();
        MultipleTargets.configure(config, provider);
        var read = Bind(config.GetDeclaration<Reader, Unit, int>(Read), "read", SharedImplementation,
            Contract<Unit>("Unit", "unit"), Contract<int>("Scalar", "integer", false), provider, reverse: false);
        var describe = Bind(config.GetDeclaration<Reader, Request, string>(Describe), "describe", "fallback-implementation",
            RequestContract(), Contract<string>("Scalar", "text", false), provider, reverse);
        RouteParts[] routeParts = readOnly ? [read] : [read, describe];
        var bindings = TypedArray(Core("CheckedTargetedRoute"), routeParts.Select(route => route.Binding).ToArray());
        var declarations = TypedArray(Core("CheckedHostRegistration`1", typeof(Reader)), routeParts.Select(route => route.Declaration).ToArray());
        var dispatcher = New(Core("CheckedTargetedDispatcher"), App, intake, bindings);
        var host = New(Core("CheckedApplicationHost`1", typeof(Reader)));
        var start = host.GetType().GetMethod("StartRoutesAsync", Instance)!.MakeGenericMethod(typeof(Provider));
        var parameters = start.GetParameters();
        var opened = New(Core("OpenedHostProvider`1", typeof(Reader)), provider, (Func<ValueTask>)(() => ValueTask.CompletedTask));
        var starting = (Task)start.Invoke(host, [provider,
            Adapt(parameters[1].ParameterType, (_, _) => declarations), Settings(), "default",
            Array.Empty<KeyValuePair<string, string>>(),
            Adapt(parameters[5].ParameterType, (type, _) => New(type, opened)), CancellationToken.None, dispatcher])!;
        await starting;
        Assert.Null(Member(starting, "Result"));
        return new(host, provider, dispatcher, read.Descriptor, describe.Descriptor,
            (ActorSqliteTargetedExecutor<Reader>)New(typeof(ActorSqliteTargetedExecutor<Reader>), host, intake, Lease));
    }

    private static RouteParts Bind<TMessage, TResult>(__DSharp_Hosting.Declaration<Reader, TMessage, TResult> registered,
        string target, string implementation, object input, object result, Provider provider, bool reverse)
    {
        var recipe = registered.Recipe;
        var declaration = New(Core("CheckedHostDeclaration`3", typeof(Reader), typeof(TMessage), typeof(TResult)),
            recipe.Target, recipe.ResourceInterface, provider, recipe.RequiresDispatcher, recipe.CreateActor, recipe.InvokeHandle);
        Set(declaration, "DefaultActorType", recipe.ActorType);
        var specializations = recipe.Specializations.ToArray();
        if (reverse) Array.Reverse(specializations);
        var ids = new Dictionary<Type, string>();
        var candidates = specializations.Select(spec =>
        {
            ids.Add(spec.ActorType, spec.Actor == "MultipleTargets.First" ? SharedImplementation : "second-implementation");
            var candidate = New(Core("CheckedHostSpecialization"), spec.Actor, spec.ActorType, spec.ResourceTypes);
            Set(candidate, "CanHandle", (Func<TMessage, bool>)(message =>
            {
                provider.PredicateVisits++;
                return ((Func<TMessage, bool>)spec.CanHandle)(message);
            }));
            Set(candidate, "CreateActor", spec.CreateActor);
            Set(candidate, "InvokeHandle", spec.InvokeHandle);
            Set(candidate, "RequiresDispatcher", spec.RequiresDispatcher);
            return candidate;
        }).ToArray();
        Set(declaration, "Specializations", TypedArray(Core("CheckedHostSpecialization"), candidates));
        var acquire = declaration.GetType().GetProperty("AcquireAttemptResource", Instance)!;
        acquire.SetValue(declaration, Adapt(acquire.PropertyType, (_, args) =>
        {
            var scope = args[1]!;
            var open = scope.GetType().GetMethod("AcquireAsync", Instance)!.MakeGenericMethod(typeof(Reader));
            return open.Invoke(scope, [(Func<CancellationToken, ValueTask<Reader>>)(_ =>
                ValueTask.FromResult<Reader>(new ScopedReader(provider))),
                (Func<Reader, ValueTask>)(reader => ((ScopedReader)reader).Release()), args[2]]);
        }));
        var descriptor = New(Core("TargetedIntakeRoute`2", typeof(TMessage), typeof(TResult)), recipe.Target, target,
            implementation, input, result);
        var binding = New(Core("CheckedTargetedRoute`2", typeof(TMessage), typeof(TResult)), descriptor, ids);
        return new(declaration, descriptor, binding);
    }

    private static object RequestContract()
    {
        var method = Core("TargetedJsonContract`1", typeof(Request)).GetMethod("InputRecord", Static)!;
        var materialize = Adapt(method.GetParameters()[3].ParameterType,
            (_, args) => new Request((int)Call(args[0]!, "ValueAt", 0)!));
        return method.Invoke(null, ["request", Schema("amount"), (Func<Request, object?[]>)(message => [message.amount]), materialize])!;
    }

    private static object Contract<T>(string method, params object[] args) =>
        Core("TargetedJsonContract`1", typeof(T)).GetMethod(method, Static)!.Invoke(null, args)!;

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

    private static object Schema(string? name = null)
    {
        var field = Core("JsonRecordField");
        return New(Core("JsonScalarRecordSchema"), name is null ? TypedArray(field) :
            TypedArray(field, New(field, name, Enum.Parse(Core("JsonRecordFieldKind"), "Integer"), false, null, null)));
    }

    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;

    private static Type Core(string name, params Type[] arguments)
    {
        var type = typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;
        return arguments.Length == 0 ? type : type.MakeGenericType(arguments);
    }

    private static object New(Type type, params object?[] arguments) => Activator.CreateInstance(type, Instance, null, arguments, null)!;
    private static object? Member(object instance, string name) => instance.GetType().GetProperty(name, Instance)!.GetValue(instance);
    private static void Set(object instance, string name, object value) => instance.GetType().GetProperty(name, Instance)!.SetValue(instance, value);
    private static object? Call(object instance, string name, params object?[] arguments) =>
        instance.GetType().GetMethod(name, Instance)!.Invoke(instance, arguments);

    private static Array TypedArray(Type type, params object[] values)
    {
        var array = Array.CreateInstance(type, values.Length);
        values.CopyTo(array, 0);
        return array;
    }

    private static Delegate Adapt(Type type, Func<Type, object?[], object?> body)
    {
        var invoke = type.GetMethod("Invoke")!;
        var parameters = invoke.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType)).ToArray();
        var boxed = Expression.NewArrayInit(typeof(object), parameters.Select(parameter => Expression.Convert(parameter, typeof(object))));
        return Expression.Lambda(type, Expression.Convert(Expression.Invoke(Expression.Constant(body),
            Expression.Constant(invoke.ReturnType, typeof(Type)), boxed), invoke.ReturnType), parameters).Compile();
    }

    private sealed record RouteParts(object Declaration, object Descriptor, object Binding);

    private sealed record ReadyHost(object Host, Provider Provider, object Dispatcher, object ReadRoute, object DescribeRoute,
        ActorSqliteTargetedExecutor<Reader> Worker) : IAsyncDisposable
    {
        internal async Task<string> SubmitRead(string id) => Invocation(await MultipleTargets.submitRead(Submit<Unit, int>(id, ReadRoute)));
        internal async Task<string> SubmitDescribe(string id, int amount) =>
            Invocation(await MultipleTargets.submitDescribe(Submit<Request, string>(id, DescribeRoute), new Request(amount)));

        private IActorDispatcher Submit<TMessage, TResult>(string id, object route) =>
            (IActorDispatcher)Dispatcher.GetType().GetMethod("ForRouteSubmission", Instance)!
                .MakeGenericMethod(typeof(TMessage), typeof(TResult)).Invoke(Dispatcher, [id, route])!;
        private static string Invocation(InvocationReceipt receipt) => ((Guid)Member(receipt, "InvocationId")!).ToString("D");
        public async ValueTask DisposeAsync() => await (Task)Call(Host, "StopAsync")!;
    }

    private sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>, Reader
    {
        internal int PredicateVisits;
        internal int Acquisitions;
        internal int Releases;
        internal List<int> Reads { get; } = [];
        public Task<int> __dsharp_method_read(int value) => throw new InvalidOperationException("Expected a scoped reader.");
    }

    private sealed class ScopedReader : Reader
    {
        private readonly Provider provider;

        internal ScopedReader(Provider provider)
        {
            this.provider = provider;
            provider.Acquisitions++;
        }

        public Task<int> __dsharp_method_read(int value)
        {
            provider.Reads.Add(value);
            return Task.FromResult(value);
        }

        internal ValueTask Release()
        {
            provider.Releases++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("ds-multiple-target-exec-");
        internal string Path => System.IO.Path.Combine(directory.FullName, "actors.db");
        internal StoreFile() => ActorSqliteDatabase.OpenAndBind(Path, App).Dispose();
        public void Dispose() => directory.Delete(recursive: true);
    }
}
