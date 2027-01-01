using System.Linq.Expressions;
using System.Reflection;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;
using Entry = DSharp.Generated.PublicationDispatchFixture.PublicationDispatch;
using Notice = DSharp.Generated.PublicationDispatchFixture.__DSharp_Record_0;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqlitePublicationDispatchTests
{
    private const string App = "generated-publication";
    private const string Target = "receiver";
    private const string Subscription = "new-subscriber";
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly MessageContract<Notice> Message = new("PublicationDispatch.Notice");

    [Fact]
    public async Task GeneratedDispatchRecoversACommittedEmptyPublicationAndFreezesNewSubscribersSeparately()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-pub-dispatch-");
        var database = Path.Combine(directory.FullName, "actor.db");
        try
        {
            ActorSqliteDatabase.OpenAndBind(database, App).Dispose();
            var lost = new ActorSqliteTargetedIntake(database, App, TimeSpan.FromDays(1),
                afterCommit: () => throw new IOException("fixture missed acknowledgement"));
            string original;
            await using (var first = await Start(lost, subscribed: false))
            {
                await Refuses("AcknowledgementUnknown", Entry.submit(first.Scope("lost"), new Notice(7)));
                original = Assert.IsType<string>(Read(database, "SELECT publication_id FROM actor_publications"));
                var accepted = Assert.IsType<ActorSqlitePublicationSnapshot>(
                    ActorSqlitePublicationReader.ReadPublication(database, App, original));
                Assert.Equal("lost", accepted.SubmissionId);
                Assert.Equal("{\"amount\":7}"u8.ToArray(), accepted.Payload);
                Assert.Equal(0L, Read(database, "SELECT count(*) FROM actor_deliveries"));
            }

            var reopened = new ActorSqliteTargetedIntake(database, App, TimeSpan.FromDays(1));
            await using var second = await Start(reopened, subscribed: true);
            var retry = second.Scope("lost");
            Assert.Equal(original, Id(await Entry.submit(retry, new Notice(7))));
            Assert.Null(ActorSqlitePublicationReader.ReadDelivery(database, App, original, Subscription));
            await Refuses("Conflict", Entry.submit(retry, new Notice(8)));

            var fresh = Id(await Entry.submit(second.Scope("fresh"), new Notice(8)));
            Assert.NotEqual(original, fresh);
            var publication = Assert.IsType<ActorSqlitePublicationSnapshot>(
                ActorSqlitePublicationReader.ReadPublication(database, App, fresh));
            Assert.Equal("{\"amount\":8}"u8.ToArray(), publication.Payload);
            Assert.Equal(new ActorSqliteDeliverySnapshot(fresh, Subscription, Target, "default"),
                ActorSqlitePublicationReader.ReadDelivery(database, App, fresh, Subscription));
            Assert.Equal(2L, Read(database, "SELECT count(*) FROM actor_publications"));
            Assert.Equal(0L, Read(database, "SELECT count(*) FROM actor_invocations"));
            Assert.Equal(0L, Read(database, "SELECT count(*) FROM actor_attempts"));
        }
        finally { directory.Delete(recursive: true); }
    }

    private static string Id(PublicationReceipt receipt) => Assert.IsType<Guid>(Member(receipt, "PublicationId")).ToString("D");

    private static object? Read(string database, string sql)
    {
        using var connection = ActorSqliteDatabase.OpenBound(database, App);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static async Task Refuses(string problem, Task<PublicationReceipt> pending)
    {
        var failure = await Record.ExceptionAsync(() => pending);
        Assert.NotNull(failure);
        Assert.Equal("CheckedPublicationException", failure.GetType().Name);
        Assert.Equal(problem, Member(failure, "Problem")!.ToString());
        Assert.Null(failure.InnerException);
    }

    // Keep the provider test behind the existing internal core assembly boundary.
    private static async Task<ReadyHost> Start(ActorSqliteTargetedIntake store, bool subscribed)
    {
        var provider = new Provider();
        var jsonField = New(Core("JsonRecordField"), "amount", Enum.Parse(Core("JsonRecordFieldKind"), "Integer"), false, null, null);
        var schema = New(Core("JsonScalarRecordSchema"), TypedArray(Core("JsonRecordField"), jsonField));
        var record = Expression.Parameter(Core("JsonScalarRecord"));
        var amount = Expression.Call(record, record.Type.GetMethod("ValueAt", Instance)!, Expression.Constant(0));
        var materialize = Expression.Lambda(Expression.New(typeof(Notice).GetConstructor([typeof(int)])!,
            Expression.Convert(amount, typeof(int))), record).Compile();
        var input = Codec<Notice>("InputRecord", "notice-v1", schema,
            (Func<Notice, object?[]>)(message => [message.amount]), materialize);
        var result = Codec<int>("Scalar", "integer", false);
        var route = New(Core("TargetedIntakeRoute`2", typeof(Notice), typeof(int)), Target, Target, "default", input, result);
        var binding = New(Core("CheckedTargetedRoute`2", typeof(Notice), typeof(int)), route, null);
        var dispatcher = New(Core("CheckedTargetedDispatcher"), App, store, TypedArray(Core("CheckedTargetedRoute"), binding));
        var declaration = New(Core("CheckedHostDeclaration`3", typeof(IProvider), typeof(Notice), typeof(int)),
            Target, "Provider", provider, false,
            (Func<IProvider, object?, object>)((_, _) => throw new InvalidOperationException("Unexpected actor construction.")),
            (Func<object, Notice, Task<int>>)((_, _) => throw new InvalidOperationException("Unexpected actor execution.")));
        Set(declaration, "DefaultActorType", typeof(Receiver));
        if (subscribed)
        {
            var subscriptionType = Core("CheckedHostSubscription");
            var subscription = New(subscriptionType, Subscription, Target, typeof(Notice));
            Set(declaration, "Subscriptions", TypedArray(subscriptionType, subscription));
            Set(declaration, "SubscriptionInput", input);
        }

        var host = New(Core("CheckedApplicationHost`1", typeof(IProvider)));
        var start = host.GetType().GetMethod("StartRoutesAsync", Instance)!.MakeGenericMethod(typeof(Provider));
        var parameters = start.GetParameters();
        var declarations = TypedArray(Core("CheckedHostRegistration`1", typeof(IProvider)), declaration);
        var acquired = New(Core("OpenedHostProvider`1", typeof(IProvider)), provider, (Func<ValueTask>)(() => ValueTask.CompletedTask));
        var pending = (Task)start.Invoke(host,
        [
            provider, Returns(parameters[1].ParameterType, declarations), Settings(), "test",
            Array.Empty<KeyValuePair<string, string>>(), Returns(parameters[5].ParameterType,
                New(parameters[5].ParameterType.GetMethod("Invoke")!.ReturnType, acquired)), CancellationToken.None, dispatcher
        ])!;
        await pending;
        Assert.Null(Member(pending, "Result"));
        return new(host, dispatcher, input);
    }

    private static object Settings()
    {
        var schema = New(Core("JsonScalarRecordSchema"), TypedArray(Core("JsonRecordField")));
        var constructor = Core("ConfigurationRegistration").GetConstructors(Instance).Single();
        var parameters = constructor.GetParameters();
        var profile = parameters[1].ParameterType.GetGenericArguments().Single();
        var bindings = Array.CreateInstance(parameters[2].ParameterType.GetGenericArguments().Single(), 0);
        return Expression.Lambda<Func<object>>(Expression.New(constructor, Expression.Constant(schema),
            Expression.Convert(Expression.Constant(TypedArray(profile, New(profile, "test", null))), parameters[1].ParameterType),
            Expression.Convert(Expression.Constant(bindings), parameters[2].ParameterType),
            Expression.Default(parameters[3].ParameterType),
            Expression.Convert(Expression.Constant((ReadOnlyMemory<byte>)"{}"u8.ToArray()), parameters[4].ParameterType),
            Expression.Default(parameters[5].ParameterType))).Compile()();
    }

    private static Type Core(string name, params Type[] arguments)
    {
        var type = typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;
        return arguments.Length == 0 ? type : type.MakeGenericType(arguments);
    }

    private static object Codec<T>(string method, params object[] arguments) =>
        Core("TargetedJsonContract`1", typeof(T)).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, arguments)!;

    private static object New(Type type, params object?[] arguments) => Activator.CreateInstance(type, Instance, null, arguments, null)!;
    private static object? Member(object instance, string name) => instance.GetType().GetProperty(name, Instance)!.GetValue(instance);
    private static void Set(object instance, string name, object value) => instance.GetType().GetProperty(name, Instance)!.SetValue(instance, value);

    private static Array TypedArray(Type type, params object[] values)
    {
        var array = Array.CreateInstance(type, values.Length);
        values.CopyTo(array, 0);
        return array;
    }

    private static Delegate Returns(Type signature, object result)
    {
        var method = signature.GetMethod("Invoke")!;
        return Expression.Lambda(signature, Expression.Constant(result, method.ReturnType),
            method.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType))).Compile();
    }

    private sealed record ReadyHost(object Host, object Dispatcher, object Input) : IAsyncDisposable
    {
        internal IActorDispatcher Scope(string submissionId) =>
            (IActorDispatcher)Dispatcher.GetType().GetMethod("ForPublicationSubmission", Instance)!.MakeGenericMethod(typeof(Notice))
                .Invoke(Dispatcher, [submissionId, Message, Input])!;

        public async ValueTask DisposeAsync() => await (Task)Host.GetType().GetMethod("StopAsync", Instance)!.Invoke(Host, null)!;
    }

    private interface IProvider;
    private sealed class Provider : IProvider;
    private sealed class Receiver;
}
