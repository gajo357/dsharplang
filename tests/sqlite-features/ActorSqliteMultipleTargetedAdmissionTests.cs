using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteMultipleTargetedAdmissionTests
{
    private const string App = "multiple-target-intake";
    private static readonly ActorRoute<Unit, int> Read = new("Demo.Read");
    private static readonly ActorRoute<Message, string> Describe = new("Demo.Describe");

    [Fact]
    public async Task CommitsDistinctTargetsAndRecoversAnExactRequestAfterItsRouteIsRemoved()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-multiple-target-intake-");
        try
        {
            var path = Path.Combine(directory.FullName, "actor.db");
            using (ActorSqliteDatabase.OpenAndBind(path, App)) { }
            var provider = new Provider();
            Func<Unit, int> unused = _ => throw new InvalidOperationException("Admission executed a handler.");
            var read = Binding(Read, "read", "reader", Contract<Unit>("Unit", "unit"), Contract<int>("Scalar", "int", false),
                provider, unused);
            var describe = Binding(Describe, "describe", "description", Contract<Message>("Record", "message", Schema("amount"),
                (Func<Message, object?[]>)(message => [message.Amount])), Contract<string>("Scalar", "text", false),
                provider, (Message _) => throw new InvalidOperationException("Admission executed a handler."));
            var predicateCalls = 0;
            var candidate = New(Core("CheckedHostSpecialization"), "Demo.Large", typeof(Large), Array.Empty<Type>());
            Set(candidate, "CanHandle", (Func<Message, bool>)(message => { predicateCalls++; return message.Amount > 10; }));
            Set(describe.Declaration, "DefaultActorType", typeof(DefaultDescription));
            Set(describe.Declaration, "Specializations", TypedArray(Core("CheckedHostSpecialization"), candidate));
            describe = describe with { Route = RouteBinding<Message, string>(describe.Descriptor,
                new Dictionary<Type, string> { [typeof(Large)] = "large" }) };

            var loseAcknowledgement = false;
            var intake = new ActorSqliteTargetedIntake(path, App, TimeSpan.FromDays(1), afterCommit: () =>
            {
                if (loseAcknowledgement) throw new IOException("Lost the receipt after commit.");
            });
            string acceptedDescription;
            await using (var host = await Start(intake, provider, read, describe))
            {
                var readReceipt = await host.Submit("read-1", read.Descriptor, Read, default);
                CheckPinned(path, Invocation(readReceipt), "read-1", "read", "reader", "{}", read.Descriptor);
                var receive = await host.Submit("describe-1", describe.Descriptor, Describe, new Message(4));
                CheckPinned(path, Invocation(receive), "describe-1", "describe", "description", "{\"amount\":4}", describe.Descriptor);
                loseAcknowledgement = true;
                await Refused("AcknowledgementUnknown", host.Submit("describe-2", describe.Descriptor, Describe, new Message(12)));
                acceptedDescription = InvocationFor(path, "describe-2");
                CheckPinned(path, acceptedDescription, "describe-2", "describe", "large", "{\"amount\":12}", describe.Descriptor);
            }
            Assert.Equal(2, predicateCalls);

            await using (var reopened = await Start(new ActorSqliteTargetedIntake(path, App, TimeSpan.FromDays(1)), provider, read))
            {
                var retained = await reopened.Submit("describe-2", describe.Descriptor, Describe, new Message(12));
                Assert.Equal(acceptedDescription, Invocation(retained));
                await Refused("Conflict", reopened.Submit("describe-2", read.Descriptor, Read, default));
                await Refused("UnknownTarget", reopened.Submit("unregistered", describe.Descriptor, Describe, new Message(12)));
            }
            Assert.Equal(2, predicateCalls);
            using var connection = ActorSqliteDatabase.OpenBound(path, App);
            using var count = connection.CreateCommand();
            count.CommandText = "SELECT count(*) FROM actor_invocation_lifecycle WHERE state = 'eligible';";
            Assert.Equal(3L, count.ExecuteScalar());
            count.CommandText = "SELECT count(*) FROM actor_attempts;";
            Assert.Equal(0L, count.ExecuteScalar());
        }
        finally { directory.Delete(recursive: true); }
    }

    private static void CheckPinned(string path, string invocation, string submission, string target, string implementation,
        string payload, object descriptor)
    {
        var work = Assert.IsType<ActorSqlitePinnedWork>(ActorSqlitePinnedWorkReader.Read(path, App, invocation));
        Assert.Equal(submission, work.SubmissionId);
        Assert.Equal(target, work.RequestedActorId);
        Assert.Equal(implementation, work.SelectedActorId);
        Assert.Equal(payload, Encoding.UTF8.GetString(work.Payload));
        Assert.Equal(((ReadOnlyMemory<byte>)Member(descriptor, "ContractMetadata")!).ToArray(), work.Contract);
        Assert.Equal("dispatch", work.Operation);
        Assert.Null(work.ParentInvocationId);
        Assert.Null(work.ParentAttemptId);
    }

    private static string InvocationFor(string path, string submission)
    {
        using var connection = ActorSqliteDatabase.OpenBound(path, App);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT invocation_id FROM actor_invocations WHERE submission_id = $submission;";
        command.Parameters.AddWithValue("$submission", submission);
        return Assert.IsType<string>(command.ExecuteScalar());
    }

    private static async Task Refused(string expected, Task<InvocationReceipt> pending)
    {
        var failure = await Record.ExceptionAsync(() => pending);
        Assert.NotNull(failure);
        Assert.Equal(expected, Member(failure, "Problem")!.ToString());
    }

    // The SQLite tests use the existing runtime reflection boundary rather than widening assembly access.
    private static RouteParts Binding<TMessage, TResult>(ActorRoute<TMessage, TResult> route, string target, string implementation,
        object input, object result, Provider provider, Func<TMessage, TResult> handle)
    {
        var declaration = New(Core("CheckedHostDeclaration`3", typeof(IProvider), typeof(TMessage), typeof(TResult)), route.Key,
            "Provider", provider, false, (Func<IProvider, object?, object>)((_, _) => new object()),
            (Func<object, TMessage, Task<TResult>>)((_, message) => Task.FromResult(handle(message))));
        var descriptor = New(Core("TargetedIntakeRoute`2", typeof(TMessage), typeof(TResult)), route.Key, target, implementation, input, result);
        return new(declaration, descriptor, RouteBinding<TMessage, TResult>(descriptor));
    }

    private static object RouteBinding<TMessage, TResult>(object descriptor, IReadOnlyDictionary<Type, string>? candidates = null) =>
        New(Core("CheckedTargetedRoute`2", typeof(TMessage), typeof(TResult)), descriptor, candidates);

    private static object Contract<T>(string method, params object[] arguments) =>
        Core("TargetedJsonContract`1", typeof(T)).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, arguments)!;

    private static async Task<ReadyHost> Start(ActorSqliteTargetedIntake intake, Provider provider, params RouteParts[] routes)
    {
        var dispatcher = New(Core("CheckedTargetedDispatcher"), App, intake,
            TypedArray(Core("CheckedTargetedRoute"), routes.Select(route => route.Route).ToArray()));
        var declarations = TypedArray(Core("CheckedHostRegistration`1", typeof(IProvider)), routes.Select(route => route.Declaration).ToArray());
        var opened = New(Core("OpenedHostProvider`1", typeof(IProvider)), provider, (Func<ValueTask>)(() => ValueTask.CompletedTask));
        var host = New(Core("CheckedApplicationHost`1", typeof(IProvider)));
        var start = host.GetType().GetMethod("StartRoutesAsync", Instance)!.MakeGenericMethod(typeof(Provider));
        var parameters = start.GetParameters();
        var pending = (Task)start.Invoke(host,
        [
            provider, ConstantDelegate(parameters[1].ParameterType, declarations), Settings(), "default",
            Array.Empty<KeyValuePair<string, string>>(), ConstantDelegate(parameters[5].ParameterType,
                New(parameters[5].ParameterType.GetMethod("Invoke")!.ReturnType, opened)), CancellationToken.None, dispatcher
        ])!;
        await pending;
        Assert.Null(Member(pending, "Result"));
        return new(host, dispatcher);
    }

    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static Type Core(string name, params Type[] arguments)
    {
        var type = typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;
        return arguments.Length == 0 ? type : type.MakeGenericType(arguments);
    }

    private static object New(Type type, params object?[] arguments) => Activator.CreateInstance(type, Instance, null, arguments, null)!;
    private static object? Member(object instance, string name) => instance.GetType().GetProperty(name, Instance)!.GetValue(instance);
    private static void Set(object instance, string name, object value) => instance.GetType().GetProperty(name, Instance)!.SetValue(instance, value);

    private static Array TypedArray(Type type, params object[] values)
    {
        var result = Array.CreateInstance(type, values.Length);
        values.CopyTo(result, 0);
        return result;
    }

    private static Delegate ConstantDelegate(Type signature, object result)
    {
        var invoke = signature.GetMethod("Invoke")!;
        return Expression.Lambda(signature, Expression.Constant(result, invoke.ReturnType),
            invoke.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType))).Compile();
    }

    private static object Schema(string? name = null)
    {
        var field = Core("JsonRecordField");
        var fields = Array.CreateInstance(field, name is null ? 0 : 1);
        if (name is not null) fields.SetValue(New(field, name, Enum.Parse(Core("JsonRecordFieldKind"), "Integer"), false, null, null), 0);
        return New(Core("JsonScalarRecordSchema"), fields);
    }

    private static object Settings()
    {
        var constructor = Core("ConfigurationRegistration").GetConstructors(Instance).Single();
        var parameters = constructor.GetParameters();
        var profile = parameters[1].ParameterType.GetGenericArguments().Single();
        var profiles = TypedArray(profile, New(profile, "default", null));
        var bindings = Array.CreateInstance(parameters[2].ParameterType.GetGenericArguments().Single(), 0);
        return Expression.Lambda<Func<object>>(Expression.New(constructor, Expression.Constant(Schema()),
            Expression.Convert(Expression.Constant(profiles), parameters[1].ParameterType),
            Expression.Convert(Expression.Constant(bindings), parameters[2].ParameterType),
            Expression.Default(parameters[3].ParameterType),
            Expression.Convert(Expression.Constant((ReadOnlyMemory<byte>)"{}"u8.ToArray()), typeof(ReadOnlyMemory<byte>?)),
            Expression.Default(parameters[5].ParameterType))).Compile()();
    }

    private static string Invocation(InvocationReceipt receipt) => ((Guid)Member(receipt, "InvocationId")!).ToString("D");

    private sealed record ReadyHost(object Host, object Dispatcher) : IAsyncDisposable
    {
        internal Task<InvocationReceipt> Submit<TMessage, TResult>(string id, object descriptor, ActorRoute<TMessage, TResult> route, TMessage message)
        {
            var factory = Dispatcher.GetType().GetMethod("ForRouteSubmission", Instance)!.MakeGenericMethod(typeof(TMessage), typeof(TResult));
            var submission = (IActorDispatcher)factory.Invoke(Dispatcher, [id, descriptor])!;
            return submission.Dispatch(route, message);
        }

        public async ValueTask DisposeAsync() => await (Task)Host.GetType().GetMethod("StopAsync", Instance)!.Invoke(Host, null)!;
    }

    private sealed record RouteParts(object Declaration, object Descriptor, object Route);
    private sealed record Message(int Amount);
    private interface IProvider;
    private sealed class Provider : IProvider;
    private readonly record struct Unit;
    private sealed class DefaultDescription;
    private sealed class Large;
}
