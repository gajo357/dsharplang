using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteSpecializedIntakeTests
{
    private const string App = "specialized-intake";
    private const string PublicTarget = "target-id";
    private const string RestartFile = "DSHARP_SPECIALIZED_INTAKE_RESTART_FILE";
    private const string RestartInvocation = "DSHARP_SPECIALIZED_INTAKE_RESTART_INVOCATION";
    private static readonly ActorRoute<Message, int> Route = new("Demo.Fallback");

    [Fact]
    public async Task CommitsTheSelectedImplementationAndRefusesAPredicateFaultBeforeWriting()
    {
        using var database = new ActorFile();
        var file = database.Path;
        var visits = new List<string>();
        var intake = Store(file);
        await using var host = await Start(intake,
            new(typeof(First), "first-id", message =>
            {
                visits.Add("first");
                if (message.Amount == -1) throw new InvalidOperationException("private predicate error");
                return message.Amount > 2;
            }),
            new(typeof(Second), "second-id", message =>
            {
                visits.Add("second");
                return message.Amount > 0;
            }));

        var fault = await Refused("PredicateFault", host.Submit("failed", new Message(-1)));
        Assert.DoesNotContain("private predicate error", fault.ToString());
        Assert.Equal(["first"], visits);
        Assert.Equal(0L, Count(file, "actor_submissions"));
        Assert.Equal(0L, Count(file, "actor_invocations"));
        Assert.Equal(0L, Count(file, "actor_invocation_lifecycle"));

        await Refused("InvalidPayload", host.Submit("invalid", null!));
        Assert.Equal(["first"], visits);
        foreach (var (amount, expected) in new[] { (4, "first-id"), (2, "second-id"), (0, "fallback-id") })
        {
            var invocation = Invocation(await host.Submit($"operation-{amount}", new Message(amount)));
            var work = Assert.IsType<ActorSqlitePinnedWork>(ActorSqlitePinnedWorkReader.Read(file, App, invocation));
            Assert.Equal(PublicTarget, work.RequestedActorId);
            Assert.Equal(expected, work.SelectedActorId);
            Assert.Equal($"operation-{amount}", work.SubmissionId);
            Assert.Equal($"{{\"amount\":{amount}}}", System.Text.Encoding.UTF8.GetString(work.Payload));
            Assert.Equal(((ReadOnlyMemory<byte>)Member(host.Registration, "ContractMetadata")!).ToArray(), work.Contract);
            Assert.Equal("dispatch", work.Operation);
            Assert.Null(work.ParentInvocationId);
            Assert.Null(work.ParentAttemptId);
        }
        Assert.Equal(["first", "first", "first", "second", "first", "second"], visits);
        Assert.Equal(3L, Count(file, "actor_invocation_lifecycle", "state = 'eligible' AND eligibility_version = 0"));
        Assert.Equal(0L, Count(file, "actor_attempts"));
    }

    [Fact]
    public async Task RecoversTheOriginalPinAfterAProcessRestartWithAChangedRecipe()
    {
        if (Environment.GetEnvironmentVariable(RestartFile) is { } restarted)
        {
            var expected = Environment.GetEnvironmentVariable(RestartInvocation)!;
            var replacementVisits = 0;
            await using var replacement = await Start(Store(restarted), new Candidate(typeof(Second), "replacement-id", _ =>
            {
                replacementVisits++;
                return true;
            }));
            Assert.Equal(expected, Invocation(await replacement.Submit("uncertain", new Message(9))));
            await Refused("Conflict", replacement.Submit("uncertain", new Message(10)));
            Assert.Equal(0, replacementVisits);
            var fresh = Invocation(await replacement.Submit("fresh", new Message(9)));
            Assert.NotEqual(expected, fresh);
            Assert.Equal("replacement-id", ActorSqlitePinnedWorkReader.Read(restarted, App, fresh)!.SelectedActorId);
            Assert.Equal(1, replacementVisits);
            return;
        }

        using var database = new ActorFile();
        var file = database.Path;
        string? committedInvocation = null;
        var intake = Store(file, () =>
        {
            using var connection = ActorSqliteDatabase.OpenBound(file, App);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT invocation_id FROM actor_invocations";
            committedInvocation = command.ExecuteScalar() as string;
            throw new IOException("lost acknowledgement");
        });
        await using (var host = await Start(intake, new Candidate(typeof(First), "removed-id", _ => true)))
            await Refused("AcknowledgementUnknown", host.Submit("uncertain", new Message(9)));
        Assert.NotNull(committedInvocation);

        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("vstest");
        start.ArgumentList.Add(typeof(ActorSqliteSpecializedIntakeTests).Assembly.Location);
        start.ArgumentList.Add($"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteSpecializedIntakeTests).FullName}.{nameof(RecoversTheOriginalPinAfterAProcessRestartWithAChangedRecipe)}");
        start.Environment[RestartFile] = file;
        start.Environment[RestartInvocation] = committedInvocation;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw;
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, output);
        Assert.Equal("removed-id", ActorSqlitePinnedWorkReader.Read(file, App, committedInvocation)!.SelectedActorId);
        Assert.Equal(2L, Count(file, "actor_invocations"));
        Assert.Equal(2L, Count(file, "actor_invocation_lifecycle", "state = 'eligible'"));
        Assert.Equal(0L, Count(file, "actor_attempts"));
    }

    private static ActorSqliteTargetedIntake Store(string file, Action? afterCommit = null) =>
        new(file, App, TimeSpan.FromDays(1), afterCommit: afterCommit);

    private static long Count(string path, string table, string filter = "1 = 1")
    {
        using var connection = ActorSqliteDatabase.OpenBound(path, App);
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT count(*) FROM {table} WHERE {filter}";
        return Assert.IsType<long>(command.ExecuteScalar());
    }

    private static async Task<Exception> Refused(string expected, Task<InvocationReceipt> pending)
    {
        var fault = await Record.ExceptionAsync(() => pending);
        Assert.NotNull(fault);
        Assert.Equal(expected, Member(fault, "Problem")!.ToString());
        Assert.Equal(PublicTarget, Member(fault, "RequestedTarget"));
        return fault;
    }

    // The SQLite provider has core access; its test assembly uses the established reflection boundary.
    private static async Task<ReadyHost> Start(ActorSqliteTargetedIntake intake, params Candidate[] candidates)
    {
        var input = Core("TargetedJsonContract`1", typeof(Message)).GetMethod("Record", Static)!.Invoke(null,
            ["input-v1", Schema("amount"), (Func<Message, object?[]>)(message => [message.Amount])]);
        var result = Core("TargetedJsonContract`1", typeof(int)).GetMethod("Scalar", Static)!.Invoke(null, ["result-v1", false]);
        var registration = New(Core("TargetedIntakeRoute`2", typeof(Message), typeof(int)), "Demo.Fallback", PublicTarget,
            "fallback-id", input, result);
        var dispatcher = New(Core("CheckedTargetedDispatcher`2", typeof(Message), typeof(int)), App, registration, intake,
            candidates.ToDictionary(candidate => candidate.Type, candidate => candidate.StableId));
        var provider = new Provider();
        var declaration = New(Core("CheckedHostDeclaration`3", typeof(IProvider), typeof(Message), typeof(int)),
            "Demo.Fallback", "Provider", provider, false, null, null);
        Set(declaration, "DefaultActorType", typeof(Fallback));
        var specialized = Array.CreateInstance(Core("CheckedHostSpecialization"), candidates.Length);
        for (var index = 0; index < candidates.Length; index++)
        {
            var candidate = candidates[index];
            var metadata = New(Core("CheckedHostSpecialization"), "Demo." + candidate.Type.Name, candidate.Type, Array.Empty<Type>());
            Set(metadata, "CanHandle", candidate.Predicate);
            specialized.SetValue(metadata, index);
        }
        Set(declaration, "Specializations", specialized);
        var opened = New(Core("OpenedHostProvider`1", typeof(IProvider)), provider, (Func<ValueTask>)(() => ValueTask.CompletedTask));
        var host = New(Core("CheckedApplicationHost`3", typeof(IProvider), typeof(Message), typeof(int)));
        var start = host.GetType().GetMethod("StartAsync", Instance)!.MakeGenericMethod(typeof(Provider));
        var arguments = start.GetParameters();
        var pending = (Task)start.Invoke(host,
        [
            provider, ConstantDelegate(arguments[1].ParameterType, declaration), Settings(), "default",
            Array.Empty<KeyValuePair<string, string>>(), ConstantDelegate(arguments[5].ParameterType,
                New(arguments[5].ParameterType.GetMethod("Invoke")!.ReturnType, opened)), CancellationToken.None, dispatcher
        ])!;
        await pending;
        Assert.Null(Member(pending, "Result"));
        return new(host, dispatcher, registration);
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
        var profiles = Array.CreateInstance(profile, 1);
        profiles.SetValue(New(profile, "default", null), 0);
        var bindings = Array.CreateInstance(parameters[2].ParameterType.GetGenericArguments().Single(), 0);
        var settings = Expression.New(constructor, Expression.Constant(Schema()),
            Expression.Convert(Expression.Constant(profiles), parameters[1].ParameterType),
            Expression.Convert(Expression.Constant(bindings), parameters[2].ParameterType),
            Expression.Default(parameters[3].ParameterType),
            Expression.Convert(Expression.Constant((ReadOnlyMemory<byte>)"{}"u8.ToArray()), typeof(ReadOnlyMemory<byte>?)),
            Expression.Default(parameters[5].ParameterType));
        return Expression.Lambda<Func<object>>(settings).Compile()();
    }

    private static string Invocation(InvocationReceipt receipt) => ((Guid)Member(receipt, "InvocationId")!).ToString("D");

    private sealed record ReadyHost(object Host, object Dispatcher, object Registration) : IAsyncDisposable
    {
        internal Task<InvocationReceipt> Submit(string id, Message message)
        {
            var submission = (IActorDispatcher)Dispatcher.GetType().GetMethod("ForSubmission", Instance)!.Invoke(Dispatcher, [id, Registration])!;
            return submission.Dispatch(Route, message);
        }

        public async ValueTask DisposeAsync() => await (Task)Host.GetType().GetMethod("StopAsync", Instance)!.Invoke(Host, null)!;
    }

    private sealed record Candidate(Type Type, string StableId, Func<Message, bool> Predicate);
    private sealed class ActorFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-specialized-sqlite-");
        internal string Path { get; }

        internal ActorFile()
        {
            Path = System.IO.Path.Combine(directory.FullName, "actor.db");
            using var connection = ActorSqliteDatabase.OpenAndBind(Path, App);
        }

        public void Dispose() => directory.Delete(recursive: true);
    }

    private sealed record Message(int Amount);
    private interface IProvider;
    private sealed class Provider : IProvider;
    private sealed class Fallback;
    private sealed class First;
    private sealed class Second;
}
