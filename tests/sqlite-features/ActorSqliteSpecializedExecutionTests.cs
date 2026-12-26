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
using Executor = DSharp.Runtime.Sqlite.ActorSqliteTargetedExecutor<DSharp.SpecializedExecutionFixture.__DSharp_Interface_0,
    DSharp.SpecializedExecutionFixture.__DSharp_Record_0, DSharp.SpecializedExecutionFixture.__DSharp_Union_1<int, string>>;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteSpecializedExecutionTests
{
    private const string App = "specialized-execution";
    private const string RestartPath = "DSHARP_SPECIALIZED_EXECUTION_PATH";
    private const string RestartInvocation = "DSHARP_SPECIALIZED_EXECUTION_INVOCATION";
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task ReorderedGeneratedRecipesUseTheOriginalPinAfterAProcessRestart()
    {
        if (Environment.GetEnvironmentVariable(RestartPath) is { } path)
        {
            await using var restarted = await Start(path, reverse: true);
            var invocation = Environment.GetEnvironmentVariable(RestartInvocation)!;
            var exit = await Execute(restarted, invocation, "first-id", ActorSqliteExitDisposition.Completed);
            Assert.Equal("{\"case\":\"Success\",\"value\":{\"code\":9}}"u8.ToArray(), Payload(exit));
            Assert.Equal(0, restarted.Provider.PredicateVisits);
            Assert.Equal([9], restarted.Provider.Reads);
            Assert.Equal(1, restarted.Provider.Acquisitions);
            Assert.Equal(1, restarted.Provider.Releases);
            return;
        }

        using var file = new StoreFile();
        string invocationId;
        await using (var initial = await Start(file.Path))
        {
            invocationId = await initial.Submit("before-restart", 9);
            Assert.Equal("first-id", ReadPin(file.Path, invocationId));
            Assert.Equal(1, initial.Provider.PredicateVisits);
            Assert.Empty(initial.Provider.Reads);
        }
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("vstest");
        start.ArgumentList.Add(typeof(ActorSqliteSpecializedExecutionTests).Assembly.Location);
        start.ArgumentList.Add($"--TestCaseFilter:FullyQualifiedName={typeof(ActorSqliteSpecializedExecutionTests).FullName}.{nameof(ReorderedGeneratedRecipesUseTheOriginalPinAfterAProcessRestart)}");
        start.Environment[RestartPath] = file.Path;
        start.Environment[RestartInvocation] = invocationId;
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
        Assert.True(process.ExitCode == 0, await stdout + await stderr);
        Assert.Equal("completed", Lifecycle(file.Path, invocationId));
        Assert.Equal("first-id", ReadPin(file.Path, invocationId));
    }

    [Fact]
    public async Task MissingOrIncompatiblePinsBlockAndCompatibleCodeReleasesTheExactBlock()
    {
        using var file = new StoreFile();
        string missing;
        string incompatible;
        await using (var initial = await Start(file.Path))
        {
            missing = await initial.Submit("removed", 10);
            incompatible = await initial.Submit("schema-changed", 11);
        }

        ActorSqliteExecutionBlock missingBlock;
        await using (var replaced = await Start(file.Path, omitFirst: true))
        {
            missingBlock = await ExpectBlock(replaced, missing, "ImplementationUnavailable");
            Assert.False(await replaced.Worker.TryReleaseBlockAsync(missing, missingBlock.Id));
        }
        ActorSqliteExecutionBlock incompatibleBlock;
        await using (var changed = await Start(file.Path, inputIdentity: "input-v2"))
        {
            incompatibleBlock = await ExpectBlock(changed, incompatible, "Incompatible");
            Assert.False(await changed.Worker.TryReleaseBlockAsync(incompatible, incompatibleBlock.Id));
        }
        await using var compatible = await Start(file.Path, reverse: true);
        Assert.False(await compatible.Worker.TryReleaseBlockAsync(missing, incompatibleBlock.Id));
        Assert.True(await compatible.Worker.TryReleaseBlockAsync(missing, missingBlock.Id));
        Assert.True(await compatible.Worker.TryReleaseBlockAsync(incompatible, incompatibleBlock.Id));
        await Execute(compatible, missing, "first-id", ActorSqliteExitDisposition.Completed);
        await Execute(compatible, incompatible, "first-id", ActorSqliteExitDisposition.Completed);
        Assert.Equal([10, 11], compatible.Provider.Reads);
        Assert.Equal(2, compatible.Provider.Releases);
        Assert.Equal(0, compatible.Provider.PredicateVisits);
    }

    [Fact]
    public async Task SelectedBusinessErrorAndHandlerFaultNeverRunAnotherBody()
    {
        using var file = new StoreFile();
        await using var host = await Start(file.Path);
        var business = await host.Submit("business", 1);
        var fault = await host.Submit("fault", 99);
        var fallback = await host.Submit("fallback", -1);
        var visits = host.Provider.PredicateVisits;
        var declined = await Execute(host, business, "second-id", ActorSqliteExitDisposition.Completed);
        Assert.Equal("{\"case\":\"Error\",\"value\":{\"reason\":\"declined\"}}"u8.ToArray(), Payload(declined));
        Assert.Equal(0, host.Provider.Acquisitions);
        var failed = await Execute(host, fault, "first-id", ActorSqliteExitDisposition.Failed);
        Assert.Null(Member(failed, "Completion"));
        Assert.Equal([99], host.Provider.Reads);
        Assert.Equal(1, host.Provider.Releases);
        var healthy = await Execute(host, fallback, "fallback-id", ActorSqliteExitDisposition.Completed);
        Assert.Equal("{\"case\":\"Success\",\"value\":{\"code\":0}}"u8.ToArray(), Payload(healthy));
        Assert.Equal([99, 0], host.Provider.Reads);
        Assert.Equal(2, host.Provider.Acquisitions);
        Assert.Equal(2, host.Provider.Releases);
        Assert.Equal(visits, host.Provider.PredicateVisits);
    }

    private static async Task<ActorSqliteExecutionBlock> ExpectBlock(ReadyHost host, string id, string reason)
    {
        var result = await host.Worker.TryRunAsync(id);
        Assert.Equal(ActorSqliteExecutionStatus.Blocked, result.Status);
        var block = Assert.IsType<ActorSqliteExecutionBlock>(result.Block);
        Assert.Equal(reason, Member(block, "Reason")!.ToString());
        Assert.Equal("first-id", block.Work.SelectedActorId);
        Assert.Equal(0, host.Provider.Acquisitions);
        Assert.Equal(0, host.Provider.PredicateVisits);
        return block;
    }

    private static async Task<ActorSqliteAttemptExit> Execute(ReadyHost host, string id, string selected, ActorSqliteExitDisposition expected)
    {
        var result = await host.Worker.TryRunAsync(id);
        Assert.Equal(ActorSqliteExecutionStatus.Exited, result.Status);
        var exit = Assert.IsType<ActorSqliteAttemptExit>(result.Exit);
        Assert.Equal(expected, exit.Disposition);
        Assert.Equal(selected, exit.Work.SelectedActorId);
        Assert.Equal("target-id", exit.Work.RequestedActorId);
        Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await host.Worker.TryRunAsync(id)).Status);
        return exit;
    }

    private static string ReadPin(string path, string id) => ActorSqlitePinnedWorkReader.Read(path, App, id)!.SelectedActorId;
    private static byte[] Payload(ActorSqliteAttemptExit exit) => Assert.IsType<byte[]>(Member(Member(exit, "Completion")!, "Payload"));

    private static string Lifecycle(string path, string id)
    {
        using var connection = ActorSqliteDatabase.OpenBound(path, App);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT state FROM actor_invocation_lifecycle WHERE invocation_id = $invocation";
        command.Parameters.AddWithValue("$invocation", id);
        return Assert.IsType<string>(command.ExecuteScalar());
    }

    // Generated fixtures and tests use the existing SQLite reflection boundary for core internals.
    private static async Task<ReadyHost> Start(string path, bool reverse = false, bool omitFirst = false, string inputIdentity = "input-v1")
    {
        var store = new ActorSqliteTargetedIntake(path, App, TimeSpan.FromDays(1));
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
        return new(host, provider, router, route, (Executor)New(typeof(Executor), host, store, Lease));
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

    private sealed record ReadyHost(object Binding, Provider Provider, object Router, object Route, Executor Worker) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await (Task)Call(Binding, "StopAsync")!;
        internal async Task<string> Submit(string id, int amount)
        {
            var dispatcher = (IActorDispatcher)Call(Router, "ForSubmission", id, Route)!;
            return ((Guid)Member(await SpecializedGenerated.submit(dispatcher, new Request(amount)), "InvocationId")!).ToString("D");
        }
    }
    private sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>, Reader
    {
        internal int PredicateVisits;
        internal int Acquisitions;
        internal int Releases;
        internal List<int> Reads { get; } = [];
        public Task<int> __dsharp_method_read(int value) => throw new InvalidOperationException("Use the attempt resource.");
    }
    private sealed class ScopedReader : Reader
    {
        private readonly Provider provider;
        internal ScopedReader(Provider provider) { this.provider = provider; provider.Acquisitions++; }
        public Task<int> __dsharp_method_read(int value)
        {
            provider.Reads.Add(value);
            return value == 99 ? Task.FromException<int>(new IOException("private execution error")) : Task.FromResult(value);
        }
        internal ValueTask Release() { provider.Releases++; return ValueTask.CompletedTask; }
    }
    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("ds-specialized-exec-");
        internal string Path => System.IO.Path.Combine(directory.FullName, "actors.db");
        internal StoreFile() => ActorSqliteDatabase.OpenAndBind(Path, App).Dispose();
        public void Dispose() => directory.Delete(recursive: true);
    }
}
