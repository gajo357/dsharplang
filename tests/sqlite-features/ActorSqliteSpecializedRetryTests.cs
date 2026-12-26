using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using DSharp.SpecializedExecutionFixture;
using Xunit;
using Answer = DSharp.SpecializedExecutionFixture.__DSharp_Union_1<int, string>;
using Reader = DSharp.SpecializedExecutionFixture.__DSharp_Interface_0;
using Request = DSharp.SpecializedExecutionFixture.__DSharp_Record_0;
using Worker = DSharp.Runtime.Sqlite.ActorSqliteTargetedExecutor<DSharp.SpecializedExecutionFixture.__DSharp_Interface_0,
    DSharp.SpecializedExecutionFixture.__DSharp_Record_0, DSharp.SpecializedExecutionFixture.__DSharp_Union_1<int, string>>;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteSpecializedRetryTests
{
    private const string App = "specialized-retry";
    private const string Target = "target-id";
    private const string FirstSelection = "first-id";
    private const string Submission = "before-restart";
    private const string RestartPath = "DSHARP_SPECIALIZED_RETRY_PATH";
    private const string RestartInvocation = "DSHARP_SPECIALIZED_RETRY_INVOCATION";
    private const int Amount = 9;
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(7);
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset FirstRetryAt = Start + Delay;
    private static readonly DateTimeOffset FinalAttemptAt = FirstRetryAt + Delay;
    private static readonly ActorSqliteRetryPolicy OriginalPolicy = new(3, Delay, true);

    [Fact]
    public async Task ReorderedGeneratedRecipesRetryTheOriginalActorUnderTheAcceptedBudget()
    {
        if (Environment.GetEnvironmentVariable(RestartPath) is { } path)
        {
            await RetryAfterRestart(path, Environment.GetEnvironmentVariable(RestartInvocation)!);
            return;
        }

        var directory = Directory.CreateTempSubdirectory("ds-specialized-retry-");
        try
        {
            var storePath = Path.Combine(directory.FullName, "actors.db");
            ActorSqliteDatabase.OpenAndBind(storePath, App).Dispose();
            var clock = new Clock(Start);
            string id;
            ActorSqliteLease first;
            ActorSqliteTargetedOwnership ownership;
            await using (var original = await OpenHost(storePath, clock, OriginalPolicy))
            {
                ownership = original.Ownership;
                id = await original.Submit(Submission, Amount);
                Assert.Equal(1, original.Provider.PredicateVisits);
                first = await RunTransientAttempt(original, id, eligibleAt: FirstRetryAt);
                Assert.Equal([Amount], original.Provider.Reads);
                Assert.Equal(1, original.Provider.Releases);
                await AssertAwaitingRetry(original, id);

                var business = await original.Submit("business-rejection", 1);
                Assert.Equal(3, original.Provider.PredicateVisits);
                var rejected = AssertExit(await original.Run(business), ActorSqliteExitDisposition.Completed);
                Assert.Equal("second-id", rejected.Work.SelectedActorId);
                Assert.Null(Member(rejected, "Fault"));
                Assert.Equal("{\"case\":\"Error\",\"value\":{\"reason\":\"declined\"}}"u8.ToArray(),
                    Assert.IsType<byte[]>(Member(Member(rejected, "Completion")!, "Payload")));
                Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await original.Run(business)).Status);
                Assert.Equal([Amount], original.Provider.Reads);
                Assert.Equal(1, original.Provider.Releases);
            }

            await Restart(storePath, id);
            clock.Now = FinalAttemptAt;
            Assert.Equal(FirstRetryAt.UtcTicks, ownership.ReadExit(first)!.EligibleAtUtcTicks);
            Assert.Null(ownership.Renew(first));
            var attempts = AttemptIds(storePath, id);
            Assert.Equal(3, attempts.Count);
            Assert.Contains(first.AttemptId, attempts);
        }
        finally { directory.Delete(recursive: true); }
    }

    private static async Task RetryAfterRestart(string path, string id)
    {
        var clock = new Clock(FirstRetryAt - TimeSpan.FromTicks(1));
        var replacement = new ActorSqliteRetryPolicy(1, TimeSpan.FromSeconds(1), false);
        await using var host = await OpenHost(path, clock, replacement, reverse: true);
        Assert.Equal(id, await host.Submit(Submission, Amount));
        Assert.Equal(0, host.Provider.PredicateVisits);
        await AssertAwaitingRetry(host, id);
        Assert.Empty(host.Provider.Reads);

        clock.Now = FirstRetryAt;
        var second = await RunTransientAttempt(host, id, eligibleAt: FinalAttemptAt);
        Assert.Equal([Amount], host.Provider.Reads);
        Assert.Equal(1, host.Provider.Releases);
        clock.Now = FinalAttemptAt - TimeSpan.FromTicks(1);
        await AssertAwaitingRetry(host, id);

        clock.Now = FinalAttemptAt;
        var third = await RunTransientAttempt(host, id, eligibleAt: null, previous: second);
        Assert.NotEqual(second.AttemptId, third.AttemptId);
        Assert.NotEqual(second.Token, third.Token);
        Assert.Null(host.Ownership.ReadExit(third with { Token = second.Token }));
        Assert.Equal(FinalAttemptAt.UtcTicks, host.Ownership.ReadExit(second)!.EligibleAtUtcTicks);
        Assert.Equal([Amount, Amount], host.Provider.Reads);
        Assert.Equal(2, host.Provider.Releases);
        Assert.Equal(0, host.Provider.PredicateVisits);
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await host.Run(id)).Status);
    }

    private static async Task<ActorSqliteLease> RunTransientAttempt(ReadyHost host, string id, DateTimeOffset? eligibleAt,
        ActorSqliteLease? previous = null)
    {
        ActorSqliteLease? lease = null;
        host.Provider.Read = _ =>
        {
            lease = Assert.IsType<ActorSqliteLease>(host.Ownership.ObserveRunning(id));
            if (previous is not null)
            {
                Assert.Null(host.Ownership.Renew(previous));
                Assert.False(host.Ownership.RecoverExpired(previous, TimeSpan.Zero));
                Assert.Equal(lease, host.Ownership.ObserveRunning(id));
            }
            return Task.FromException<int>(Transient());
        };
        var exit = AssertExit(await host.Run(id),
            eligibleAt.HasValue ? ActorSqliteExitDisposition.Rescheduled : ActorSqliteExitDisposition.Failed);
        Assert.Equal(id, exit.Work.InvocationId);
        Assert.Equal(Submission, exit.Work.SubmissionId);
        Assert.Equal(Target, exit.Work.RequestedActorId);
        Assert.Equal(FirstSelection, exit.Work.SelectedActorId);
        Assert.Equal(eligibleAt?.UtcTicks, exit.EligibleAtUtcTicks);
        var primary = Member(Member(exit, "Fault")!, "Primary")!;
        Assert.Equal("transient_handle", Member(primary, "Classification"));
        return Assert.IsType<ActorSqliteLease>(lease);
    }

    private static ActorSqliteAttemptExit AssertExit(ActorSqliteExecutionResult result, ActorSqliteExitDisposition disposition)
    {
        Assert.Equal(ActorSqliteExecutionStatus.Exited, result.Status);
        var exit = Assert.IsType<ActorSqliteAttemptExit>(result.Exit);
        Assert.Equal(disposition, exit.Disposition);
        return exit;
    }

    private static async Task AssertAwaitingRetry(ReadyHost host, string id)
    {
        Assert.Null(host.Ownership.ObserveRunning(id));
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await host.Run(id)).Status);
    }

    private static List<string> AttemptIds(string path, string id)
    {
        using var connection = ActorSqliteDatabase.OpenBound(path, App);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT attempt_id FROM actor_attempts WHERE application_id = $app AND invocation_id = $invocation";
        command.Parameters.AddWithValue("$app", App);
        command.Parameters.AddWithValue("$invocation", id);
        using var reader = command.ExecuteReader();
        var ids = new List<string>();
        while (reader.Read()) ids.Add(reader.GetString(0));
        return ids;
    }

    private static async Task Restart(string path, string id)
    {
        var command = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        command.ArgumentList.Add("vstest");
        command.ArgumentList.Add(typeof(ActorSqliteSpecializedRetryTests).Assembly.Location);
        command.ArgumentList.Add($"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteSpecializedRetryTests).FullName}.{nameof(ReorderedGeneratedRecipesRetryTheOriginalActorUnderTheAcceptedBudget)}");
        command.Environment[RestartPath] = path;
        command.Environment[RestartInvocation] = id;
        using var process = Process.Start(command)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw;
        }
        Assert.True(process.ExitCode == 0, await output + await errors);
    }

    // The SQLite feature assembly uses the existing reflective core binding boundary.
    private static async Task<ReadyHost> OpenHost(string path, Clock clock, ActorSqliteRetryPolicy policy, bool reverse = false)
    {
        var intake = new ActorSqliteTargetedIntake(path, App, TimeSpan.FromDays(1), clock,
            retryPolicies: new Dictionary<string, ActorSqliteRetryPolicy> { [Target] = policy });
        var provider = new Provider();
        var config = new __DSharp_Hosting.ApplicationConfig();
        SpecializedGenerated.configure(config, provider);
        var recipe = config.GetDeclaration<Reader, Request, Answer>().Recipe;
        var specs = recipe.Specializations.ToArray();
        var ids = new Dictionary<Type, string> { [specs[0].ActorType] = FirstSelection, [specs[1].ActorType] = "second-id" };
        if (reverse) Array.Reverse(specs);
        var input = Core("TargetedJsonContract`1", typeof(Request)).GetMethod("InputRecord", Static)!;
        var inputCodec = input.Invoke(null, ["input", Schema("amount", "Integer"),
            (Func<Request, object?[]>)(request => [request.amount]), Adapt(input.GetParameters()[3].ParameterType,
                (_, args) => new Request((int)Call(args[0]!, "ValueAt", 0)!))]);
        var result = Core("TargetedJsonContract`1", typeof(Answer)).GetMethod("Result", Static)!;
        var success = Schema("code", "Integer");
        var error = Schema("reason", "String");
        var resultCodec = result.Invoke(null, ["result", success, error, Adapt(result.GetParameters()[3].ParameterType, (type, args) =>
        {
            var answer = (Answer)args[0]!;
            return answer.__dsharp_tag == 0
                ? New(type, true, Record(success, answer.__dsharp_case_0_item_0))
                : New(type, false, Record(error, answer.__dsharp_case_1_item_0));
        })]);
        var route = New(Core("TargetedIntakeRoute`2", typeof(Request), typeof(Answer)), recipe.Target, Target, "fallback-id", inputCodec, resultCodec);
        var dispatcher = New(Core("CheckedTargetedDispatcher`2", typeof(Request), typeof(Answer)), App, route, intake, ids);
        var declaration = New(Core("CheckedHostDeclaration`3", typeof(Reader), typeof(Request), typeof(Answer)),
            recipe.Target, recipe.ResourceInterface, provider, recipe.RequiresDispatcher, recipe.CreateActor, recipe.InvokeHandle);
        Set(declaration, "DefaultActorType", recipe.ActorType);
        var candidates = Array.CreateInstance(Core("CheckedHostSpecialization"), specs.Length);
        for (var index = 0; index < specs.Length; index++)
        {
            var spec = specs[index];
            var candidate = New(Core("CheckedHostSpecialization"), spec.Actor, spec.ActorType, spec.ResourceTypes);
            Set(candidate, "CanHandle", (Func<Request, bool>)(request =>
            {
                provider.PredicateVisits++;
                return ((Func<Request, bool>)spec.CanHandle)(request);
            }));
            Set(candidate, "CreateActor", spec.CreateActor);
            Set(candidate, "InvokeHandle", spec.InvokeHandle);
            Set(candidate, "RequiresDispatcher", spec.RequiresDispatcher);
            candidates.SetValue(candidate, index);
        }
        Set(declaration, "Specializations", candidates);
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
        var startup = (Task)start.Invoke(host, [provider, Adapt(parameters[1].ParameterType, (_, _) => declaration), Settings(), "default",
            Array.Empty<KeyValuePair<string, string>>(), Adapt(parameters[5].ParameterType, (type, _) =>
                New(type, New(Core("OpenedHostProvider`1", typeof(Reader)), provider, (Func<ValueTask>)(() => ValueTask.CompletedTask)))),
            CancellationToken.None, dispatcher])!;
        await startup;
        Assert.Null(Member(startup, "Result"));
        return new(host, provider, dispatcher, route, (Worker)New(typeof(Worker), host, intake, Lease), intake.OpenOwnership(Lease));
    }

    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static Type Core(string name, params Type[] arguments)
    {
        var type = typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;
        return arguments.Length == 0 ? type : type.MakeGenericType(arguments);
    }
    private static object New(Type type, params object?[] args) => Activator.CreateInstance(type, Instance, null, args, null)!;
    private static object? Member(object owner, string name) => owner.GetType().GetProperty(name, Instance)!.GetValue(owner);
    private static void Set(object owner, string name, object value) => owner.GetType().GetProperty(name, Instance)!.SetValue(owner, value);
    private static object? Call(object owner, string name, params object?[] args) => owner.GetType().GetMethod(name, Instance)!.Invoke(owner, args);
    private static Exception Transient() => (Exception)Activator.CreateInstance(Core("TransientActorExecutionException"), nonPublic: true)!;

    private static Delegate Adapt(Type type, Func<Type, object?[], object?> body)
    {
        var invoke = type.GetMethod("Invoke")!;
        var parameters = invoke.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType, parameter.Name)).ToArray();
        var args = Expression.NewArrayInit(typeof(object), parameters.Select(parameter => Expression.Convert(parameter, typeof(object))));
        var result = Expression.Invoke(Expression.Constant(body), Expression.Constant(invoke.ReturnType, typeof(Type)), args);
        return Expression.Lambda(type, Expression.Convert(result, invoke.ReturnType), parameters).Compile();
    }

    private static object Schema(string? name = null, string? kind = null)
    {
        var field = Core("JsonRecordField");
        var fields = Array.CreateInstance(field, name is null ? 0 : 1);
        if (name is not null) fields.SetValue(New(field, name, Enum.Parse(Core("JsonRecordFieldKind"), kind!), false, null, null), 0);
        return New(Core("JsonScalarRecordSchema"), fields);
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
            Expression.Convert(Expression.Constant(bindings), parameters[2].ParameterType), Expression.Default(parameters[3].ParameterType),
            Expression.Convert(Expression.Constant((ReadOnlyMemory<byte>)"{}"u8.ToArray()), parameters[4].ParameterType),
            Expression.Default(parameters[5].ParameterType));
        return Expression.Lambda<Func<object>>(settings).Compile()();
    }

    private sealed record ReadyHost(object Host, Provider Provider, object Dispatcher, object Route, Worker Worker,
        ActorSqliteTargetedOwnership Ownership) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await (Task)Call(Host, "StopAsync")!;
        internal Task<ActorSqliteExecutionResult> Run(string id) => Worker.TryRunAsync(id);
        internal async Task<string> Submit(string submission, int amount)
        {
            var dispatcher = (IActorDispatcher)Call(Dispatcher, "ForSubmission", submission, Route)!;
            return ((Guid)Member(await SpecializedGenerated.submit(dispatcher, new Request(amount)), "InvocationId")!).ToString("D");
        }
    }

    private sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>, Reader
    {
        internal int PredicateVisits;
        internal int Releases;
        internal List<int> Reads { get; } = [];
        internal Func<int, Task<int>> Read { get; set; } = _ => throw new InvalidOperationException("Unexpected actor body.");
        public Task<int> __dsharp_method_read(int value) => throw new InvalidOperationException("Use the attempt resource.");
    }

    private sealed class ScopedReader(Provider provider) : Reader
    {
        public Task<int> __dsharp_method_read(int value)
        {
            provider.Reads.Add(value);
            return provider.Read(value);
        }
        internal ValueTask Release() { provider.Releases++; return ValueTask.CompletedTask; }
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
