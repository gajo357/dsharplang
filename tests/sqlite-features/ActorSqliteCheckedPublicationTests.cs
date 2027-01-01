using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqliteCheckedPublicationTests
{
    private const string App = "checked-publication";
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(15);

    [Fact]
    public async Task PersistsEveryExplicitRouteWithOneMessageContractAndItsOwnPin()
    {
        using var file = new ActorFile();
        var visits = 0;
        await using var host = await Start(file.Store(), ["audit", "notice"], message =>
        {
            visits++;
            return message.Amount > 0;
        });

        var publication = Receipt(host.Submit("notice-1", new Notice(7)), "Created", "audit", "digest", "notice");
        var stored = Assert.IsType<ActorSqlitePublicationSnapshot>(
            ActorSqlitePublicationReader.ReadPublication(file.Database, App, publication.ToString("D")));
        Assert.Equal("notice-1", stored.SubmissionId);
        Assert.Equal("{\"amount\":7}", Encoding.UTF8.GetString(stored.Payload));
        Assert.Equal((byte[])Member(Member(host.Input, "Metadata")!, "Bytes")!, stored.Contract);
        Assert.Empty(stored.Options);

        AssertPin(file, publication, "audit", "notice-target", "special");
        AssertPin(file, publication, "notice", "notice-target", "special");
        AssertPin(file, publication, "digest", "digest-target", "digest-default");
        Assert.Equal(2, visits);
        Assert.Equal(0, file.Count("actor_invocations"));
        Assert.Equal(0, file.Count("actor_attempts"));
    }

    [Fact]
    public async Task CommitsAValidEmptyPublicationWhenNoRouteSubscribes()
    {
        using var file = new ActorFile();
        await using var host = await Start(file.Store(), [], _ => throw new InvalidOperationException(),
            includeDigest: false);
        var publication = Receipt(host.Submit("empty", new Notice(0)), "Created");
        Assert.NotNull(ActorSqlitePublicationReader.ReadPublication(file.Database, App, publication.ToString("D")));
        Assert.Equal(1, file.Count("actor_publications"));
        Assert.Equal(0, file.Count("actor_deliveries"));
        Assert.Equal(0, file.Count("actor_invocations"));
    }

    [Fact]
    public async Task AFailedPredicateOrInvalidPayloadLeavesNoPublication()
    {
        using var file = new ActorFile();
        await using var host = await Start(file.Store(), ["notice"], _ => throw new InvalidOperationException("private detail"));
        var refused = Refused(() => host.Submit("fault", new Notice(1)), "PredicateFault", "notice");
        Assert.DoesNotContain("private detail", refused.ToString());
        Refused(() => host.Submit("bad-message", null!), "InvalidPayload");
        Assert.Equal(0, file.Count("actor_submissions"));
        Assert.Equal(0, file.Count("actor_publications"));
        Assert.Equal(0, file.Count("actor_deliveries"));
    }

    [Fact]
    public async Task RefusesAnIncompatibleBoundInputBeforeEvaluatingAnyPredicate()
    {
        using var file = new ActorFile();
        var visits = 0;
        await using var host = await Start(file.Store(), ["notice"], _ => { visits++; return true; },
            incompatibleNoticeBinding: true);
        Refused(() => host.Submit("wrong-codec", new Notice(2)), "IncompatibleContract", "notice");
        Assert.Equal(0, visits);
        Assert.Equal(0, file.Count("actor_submissions"));
    }

    [Fact]
    public async Task RetryAfterLostAcknowledgementReturnsOldPinsBeforeSelectingWithAChangedHost()
    {
        using var file = new ActorFile();
        var lost = new IOException("fixture acknowledgement failure");
        await using (var original = await Start(file.Store(() => throw lost), ["notice"], _ => true))
        {
            var error = Assert.Throws<ActorSqlitePublicationUncertainException>(() => original.Submit("retry", new Notice(4)));
            Assert.Same(lost, error.InnerException);
        }

        var originalId = Guid.Parse((string)file.Scalar("SELECT publication_id FROM actor_publications"));
        var visits = 0;
        await using var changed = await Start(file.Store(), ["replacement"], _ => { visits++; return false; },
            specializationId: "replacement-special");
        var retained = Receipt(changed.Submit("retry", new Notice(4)), "Existing", "digest", "notice");
        Assert.Equal(originalId, retained);
        AssertPin(file, retained, "notice", "notice-target", "special");
        Assert.Equal("Conflict", Member(changed.Submit("retry", new Notice(5)), "Kind")!.ToString());
        Assert.Equal(0, visits);

        var fresh = Receipt(changed.Submit("fresh", new Notice(4)), "Created", "digest", "replacement");
        Assert.NotEqual(retained, fresh);
        AssertPin(file, fresh, "replacement", "notice-target", "notice-default");
        Assert.Equal(1, visits);
        Assert.Equal(2, file.Count("actor_publications"));
    }

    [Fact]
    public async Task ShutdownDrainsAdmittedPublicationAndRejectsAnUnboundStore()
    {
        using var file = new ActorFile();
        var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var acknowledge = new ManualResetEventSlim();
        var released = false;
        await using var host = await Start(file.Store(() =>
        {
            committed.SetResult();
            if (!acknowledge.Wait(Deadline)) throw new TimeoutException();
        }), ["notice"], _ => true, release: () => { released = true; return ValueTask.CompletedTask; });

        Refused(() => host.Submit("wrong-store", new Notice(1), file.Store()), "HostUnavailable");
        Assert.Equal(0, file.Count("actor_publications"));
        var accepting = Task.Run(() => host.Submit("admitted", new Notice(1)));
        try
        {
            await committed.Task.WaitAsync(Deadline);
            Assert.Equal(1, file.Count("actor_publications"));
            Assert.False(accepting.IsCompleted);
            var stopping = host.Stop();
            Assert.False(stopping.IsCompleted);
            Assert.False(released);
            Refused(() => host.Submit("too-late", new Notice(0)), "HostUnavailable");
            acknowledge.Set();
            Receipt(await accepting.WaitAsync(Deadline), "Created", "digest", "notice");
            await stopping.WaitAsync(Deadline);
            Assert.True(released);
        }
        finally
        {
            acknowledge.Set();
            await accepting.WaitAsync(Deadline);
        }
    }

    private static void AssertPin(ActorFile file, Guid publication, string subscription, string target, string implementation)
    {
        Assert.Equal(new ActorSqliteDeliverySnapshot(publication.ToString("D"), subscription, target, implementation),
            ActorSqlitePublicationReader.ReadDelivery(file.Database, App, publication.ToString("D"), subscription));
    }

    private static Guid Receipt(object outcome, string kind, params string[] subscriptionIds)
    {
        Assert.Equal(kind, Member(outcome, "Kind")!.ToString());
        var record = Member(outcome, "Record")!;
        var ids = ((IEnumerable)Member(record, "Intents")!).Cast<object>()
            .Select(intent => (string)Member(intent, "SubscriptionId")!);
        Assert.Equal(subscriptionIds, ids);
        return Assert.IsType<Guid>(Member(record, "PublicationId"));
    }

    private static Exception Refused(Action submit, string problem, string? subscription = null)
    {
        var failure = Record.Exception(submit);
        Assert.NotNull(failure);
        Assert.Equal("CheckedPublicationException", failure.GetType().Name);
        Assert.Equal(problem, Member(failure, "Problem")!.ToString());
        Assert.Equal(subscription, Member(failure, "SubscriptionId"));
        return failure;
    }

    // Use the existing provider test assembly boundary for internal core types.
    private static async Task<ReadyHost> Start(ActorSqliteTargetedIntake store, string[] subscriptions, Func<Notice, bool> predicate,
        bool includeDigest = true, bool incompatibleNoticeBinding = false, string specializationId = "special",
        Func<ValueTask>? release = null)
    {
        var provider = new Provider();
        var input = Input("publication-input");
        var noticeBinding = incompatibleNoticeBinding ? Input("other-input") : input;
        var routes = new[]
        {
            Route<int>(provider, "Notice", input, noticeBinding, subscriptions, predicate, specializationId),
            Route<string>(provider, "Digest", input, input, includeDigest ? ["digest"] : []),
            Route<int>(provider, "Direct", input, input, [])
        };
        var dispatcher = New(Core("CheckedTargetedDispatcher"), App, store,
            TypedArray(Core("CheckedTargetedRoute"), routes.Select(route => route.Binding).ToArray()));
        var host = New(Core("CheckedApplicationHost`1", typeof(IProvider)));
        var start = host.GetType().GetMethod("StartRoutesAsync", Instance)!.MakeGenericMethod(typeof(Provider));
        var parameters = start.GetParameters();
        var declarations = TypedArray(Core("CheckedHostRegistration`1", typeof(IProvider)), routes.Select(route => route.Declaration).ToArray());
        var opened = New(Core("OpenedHostProvider`1", typeof(IProvider)), provider, release ?? (() => ValueTask.CompletedTask));
        var ready = (Task)start.Invoke(host, [provider, Adapt(parameters[1].ParameterType, _ => declarations),
            Settings(), "default", Array.Empty<KeyValuePair<string, string>>(),
            Adapt(parameters[5].ParameterType, _ => New(parameters[5].ParameterType.GetMethod("Invoke")!.ReturnType, opened)),
            CancellationToken.None, dispatcher])!;
        await ready;
        Assert.Null(Member(ready, "Result"));
        return new(host, store, input);
    }

    private static (object Declaration, object Binding) Route<TResult>(Provider provider, string localKey,
        object subscriptionInput, object boundInput, string[] subscriptions, Func<Notice, bool>? predicate = null,
        string specializationId = "special")
    {
        var declaration = New(Core("CheckedHostDeclaration`3", typeof(IProvider), typeof(Notice), typeof(TResult)),
            localKey, "Provider", provider, false, (Func<IProvider, object?, object>)((_, _) => throw new InvalidOperationException()),
            (Func<object, Notice, Task<TResult>>)((_, _) => throw new InvalidOperationException()));
        Set(declaration, "DefaultActorType", typeof(Fallback));
        Set(declaration, "SubscriptionInput", subscriptionInput);
        var subscriptionType = Core("CheckedHostSubscription");
        Set(declaration, "Subscriptions", TypedArray(subscriptionType,
            subscriptions.Select(id => New(subscriptionType, id, localKey, typeof(Notice))).ToArray()));
        var ids = new Dictionary<Type, string>();
        if (predicate is not null)
        {
            var candidateType = Core("CheckedHostSpecialization");
            var candidate = New(candidateType, localKey + ".Special", typeof(Special), Array.Empty<Type>());
            Set(candidate, "CanHandle", predicate);
            Set(declaration, "Specializations", TypedArray(candidateType, candidate));
            ids.Add(typeof(Special), specializationId);
        }

        var target = localKey.ToLowerInvariant();
        var result = Core("TargetedJsonContract`1", typeof(TResult)).GetMethod("Scalar", Static)!
            .Invoke(null, [typeof(TResult).Name, false]);
        var descriptor = New(Core("TargetedIntakeRoute`2", typeof(Notice), typeof(TResult)), localKey,
            target + "-target", target + "-default", boundInput, result);
        return (declaration, New(Core("CheckedTargetedRoute`2", typeof(Notice), typeof(TResult)), descriptor, ids));
    }

    private static object Input(string id)
    {
        var method = Core("TargetedJsonContract`1", typeof(Notice)).GetMethod("InputRecord", Static)!;
        var materialize = Adapt(method.GetParameters()[3].ParameterType, args =>
            new Notice((int)args[0]!.GetType().GetMethod("ValueAt", Instance)!.Invoke(args[0], [0])!));
        return method.Invoke(null, [id, Schema("amount"), (Func<Notice, object?[]>)(message => [message.Amount]), materialize])!;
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

    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;

    private static Type Core(string name, params Type[] arguments)
    {
        var type = typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;
        return arguments.Length == 0 ? type : type.MakeGenericType(arguments);
    }

    private static object New(Type type, params object?[] args) => Activator.CreateInstance(type, Instance, null, args, null)!;
    private static object? Member(object instance, string name) => instance.GetType().GetProperty(name, Instance)!.GetValue(instance);
    private static void Set(object instance, string name, object value) => instance.GetType().GetProperty(name, Instance)!.SetValue(instance, value);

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

    private sealed record ReadyHost(object Host, ActorSqliteTargetedIntake Store, object Input) : IAsyncDisposable
    {
        internal object Submit(string id, Notice message, ActorSqliteTargetedIntake? store = null)
        {
            try
            {
                return Host.GetType().GetMethod("AcceptPublication", Instance)!.MakeGenericMethod(typeof(Notice))
                    .Invoke(Host, [store ?? Store, id, Input, message])!;
            }
            catch (TargetInvocationException error) when (error.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                throw;
            }
        }

        internal Task Stop() => (Task)Host.GetType().GetMethod("StopAsync", Instance)!.Invoke(Host, null)!;
        public async ValueTask DisposeAsync() => await Stop();
    }

    private sealed record Notice(int Amount);
    private interface IProvider;
    private sealed class Provider : IProvider;
    private sealed class Fallback;
    private sealed class Special;

    private sealed class ActorFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-checked-publication-");
        internal string Database => Path.Combine(directory.FullName, "actors.db");

        internal ActorFile() => ActorSqliteDatabase.OpenAndBind(Database, App).Dispose();
        internal ActorSqliteTargetedIntake Store(Action? afterCommit = null) =>
            new(Database, App, TimeSpan.FromDays(1), afterCommit: afterCommit);
        internal long Count(string table) => Assert.IsType<long>(Scalar($"SELECT count(*) FROM {table}"));

        internal object Scalar(string sql)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Database, App);
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar()!;
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
