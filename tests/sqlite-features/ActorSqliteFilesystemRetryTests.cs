using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using DSharp.Generated.FilesystemRetryFixture;
using DSharp.Runtime;
using Xunit;
using Files = DSharp.Generated.FilesystemRetryFixture.__DSharp_Interface_0;
using Request = DSharp.Generated.FilesystemRetryFixture.__DSharp_Record_0;
using WriteResult = DSharp.Generated.FilesystemRetryFixture.__DSharp_Record_1;
using Worker = DSharp.Runtime.Sqlite.ActorSqliteTargetedExecutor<DSharp.Generated.FilesystemRetryFixture.__DSharp_Interface_0, DSharp.Generated.FilesystemRetryFixture.__DSharp_Record_0, DSharp.Generated.FilesystemRetryFixture.__DSharp_Record_1>;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteFilesystemRetryTests
{
    private const string App = "filesystem-retry";
    private const string Target = "writer";
    private const string Selected = "writer-v1";
    private const string Submission = "write-report";
    private const string Destination = "report.txt";
    private const string Contents = "café\n";
    private const string RestartDirectory = "DSHARP_FILESYSTEM_RETRY_DIRECTORY";
    private const string RestartInvocation = "DSHARP_FILESYSTEM_RETRY_INVOCATION";
    private static readonly byte[] Result = "{\"bytes\":6}"u8.ToArray();
    private static readonly DateTimeOffset Start = new(2026, 12, 26, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(7);
    private static readonly DateTimeOffset Due = Start + Delay;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task RepeatsACompletedReplacementWhenSqliteRetriesAfterRestart()
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            return;

        if (Environment.GetEnvironmentVariable(RestartDirectory) is { } restartDirectory)
        {
            var invocation = Assert.IsType<string>(Environment.GetEnvironmentVariable(RestartInvocation));
            await RetryAfterRestart(restartDirectory, invocation);
            return;
        }

        var directory = Directory.CreateTempSubdirectory("ds-filesystem-retry-");
        try
        {
            var root = Directory.CreateDirectory(Root(directory.FullName)).FullName;
            var store = Database(directory.FullName);
            ActorSqliteDatabase.OpenAndBind(store, App).Dispose();
            await File.WriteAllTextAsync(Path.Combine(root, Destination), "old report");

            var settings = new Dictionary<string, ActorSqliteRetryPolicy> { [Target] = new(2, Delay, true) };
            var intake = new ActorSqliteTargetedIntake(store, App, TimeSpan.FromDays(1), new Clock(Start), retryPolicies: settings);
            var provider = new Provider(faultAfterPublish: true);
            string id;
            await using (var host = await OpenHost(intake, provider, root))
            {
                id = await host.Submit(new Request(Destination, Contents));
                Assert.Equal("old report", await File.ReadAllTextAsync(Path.Combine(root, Destination)));

                var failed = await Run(host, id, ActorSqliteExitDisposition.Rescheduled);
                Assert.Equal(Due.UtcTicks, failed.EligibleAtUtcTicks);
                var fault = Property(failed, "Fault");
                Assert.NotNull(fault);
                var primary = Property(fault, "Primary")!;
                Assert.Equal("transient_handle", Property(primary, "Classification"));
                Assert.Empty(Assert.IsType<byte[]>(Property(primary, "Diagnostic")));
                Assert.Empty(Assert.IsType<byte[]>(Property(primary, "Metadata")));
                Assert.Empty(Assert.IsAssignableFrom<System.Collections.IEnumerable>(Property(fault, "Cleanup")));
                Assert.Null(Property(failed, "Completion"));
                Assert.Equal((1, 1, 1, 0), provider.Counts);
                await AssertPublished(root);
            }
            Assert.Equal((1, 1, 1, 1), provider.Counts);

            await RunReplacementProcess(directory.FullName, id);
            await AssertPublished(root);
            using var connection = ActorSqliteDatabase.OpenBound(store, App);
            using var query = connection.CreateCommand();
            query.CommandText = """
                SELECT outcome_kind, payload FROM actor_attempt_exits
                WHERE application_id = $app AND invocation_id = $invocation ORDER BY outcome_kind
                """;
            query.Parameters.AddWithValue("$app", App);
            query.Parameters.AddWithValue("$invocation", id);
            using var exits = query.ExecuteReader();
            Assert.True(exits.Read());
            Assert.Equal("normal", exits.GetString(0));
            Assert.Equal(Result, exits.GetFieldValue<byte[]>(1));
            Assert.True(exits.Read());
            Assert.Equal("reported_fault", exits.GetString(0));
            Assert.Empty(exits.GetFieldValue<byte[]>(1));
            Assert.False(exits.Read());
        }
        finally { directory.Delete(recursive: true); }
    }

    private static async Task RetryAfterRestart(string directory, string id)
    {
        var root = Root(directory);
        var clock = new Clock(Due.AddTicks(-1));
        var intake = new ActorSqliteTargetedIntake(Database(directory), App, TimeSpan.FromDays(1), clock);
        var provider = new Provider(faultAfterPublish: false);
        await using (var host = await OpenHost(intake, provider, root))
        {
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await host.Worker.TryRunAsync(id)).Status);
            Assert.Equal((0, 0, 0, 0), provider.Counts);
            await AssertPublished(root);

            clock.Now = Due;
            var completed = await Run(host, id, ActorSqliteExitDisposition.Completed);
            Assert.Equal(Result, Assert.IsType<byte[]>(Property(Property(completed, "Completion")!, "Payload")));
            Assert.Null(Property(completed, "Fault"));
            Assert.Equal(ActorSqliteExecutionStatus.NotClaimed, (await host.Worker.TryRunAsync(id)).Status);
            Assert.Equal((1, 1, 1, 0), provider.Counts);
        }
        Assert.Equal((1, 1, 1, 1), provider.Counts);
        await AssertPublished(root);
    }

    private static async Task<ActorSqliteAttemptExit> Run(ReadyHost host, string id, ActorSqliteExitDisposition expected)
    {
        var execution = await host.Worker.TryRunAsync(id).WaitAsync(Wait);
        Assert.Equal(ActorSqliteExecutionStatus.Exited, execution.Status);
        var exit = Assert.IsType<ActorSqliteAttemptExit>(execution.Exit);
        Assert.Equal(expected, exit.Disposition);
        Assert.Equal(id, exit.Work.InvocationId);
        Assert.Equal(Submission, exit.Work.SubmissionId);
        Assert.Equal(Target, exit.Work.RequestedActorId);
        Assert.Equal(Selected, exit.Work.SelectedActorId);
        return exit;
    }

    private static async Task AssertPublished(string root)
    {
        var file = Assert.Single(Directory.GetFileSystemEntries(root));
        Assert.Equal(Path.Combine(root, Destination), file);
        Assert.Equal(Encoding.UTF8.GetBytes(Contents), await File.ReadAllBytesAsync(file));
    }

    private static string Root(string directory) => Path.Combine(directory, "confined");
    private static string Database(string directory) => Path.Combine(directory, "actors.db");

    private static async Task RunReplacementProcess(string directory, string id)
    {
        var test = typeof(ActorSqliteFilesystemRetryTests);
        var launch = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { "vstest", test.Assembly.Location,
                $"--TestCaseFilter:FullyQualifiedName={test.FullName}.{nameof(RepeatsACompletedReplacementWhenSqliteRetriesAfterRestart)}" }
        };
        launch.Environment[RestartDirectory] = directory;
        launch.Environment[RestartInvocation] = id;
        using var process = Process.Start(launch)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException("The SQLite retry process did not finish.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, output);
    }

    private sealed class Provider(bool faultAfterPublish) : __DSharp_Hosting.ResourceProvider<Files>
    {
        private int acquired;
        private int published;
        private int released;
        private int closed;
        internal (int Acquired, int Published, int Released, int Closed) Counts => (acquired, published, released, closed);

        internal object Open(string root)
        {
            var capability = (IDisposable)Construct(CoreType("ConfinedFilesystemReplacer"), root, 32);
            return Construct(CoreType("OpenedHostProvider`1").MakeGenericType(typeof(Files)),
                new Binding(this, capability, CancellationToken.None, shared: true), (Func<ValueTask>)(() =>
                {
                    capability.Dispose();
                    closed++;
                    return ValueTask.CompletedTask;
                }));
        }

        internal ValueTask<Files> Acquire(Binding shared, object scope, CancellationToken token)
        {
            Assert.True(shared.Shared);
            var acquire = scope.GetType().GetMethod("AcquireAsync", Instance)!.MakeGenericMethod(typeof(Files));
            return (ValueTask<Files>)Invoke(acquire, scope,
                (Func<CancellationToken, ValueTask<Files>>)(attemptToken =>
                {
                    acquired++;
                    return ValueTask.FromResult<Files>(new Binding(this, shared.Capability, attemptToken, shared: false));
                }),
                (Func<Files, ValueTask>)(file =>
                {
                    ((Binding)file).Release();
                    released++;
                    return ValueTask.CompletedTask;
                }), token)!;
        }

        internal sealed class Binding(Provider owner, IDisposable capability, CancellationToken token, bool shared) : Files
        {
            private bool used;
            private bool released;
            internal IDisposable Capability => capability;
            internal bool Shared => shared;

            public async Task<int> __dsharp_method_replace(string name, string contents)
            {
                Assert.False(shared || used || released);
                used = true;
                var bytes = ImmutableArray.CreateRange(Encoding.UTF8.GetBytes(contents));
                await (Task)Call(capability, "ReplaceAsync", name, bytes, token)!;
                owner.published++;
                if (owner.ShouldFault)
                    throw (Exception)Construct(CoreType("TransientActorExecutionException"));
                return bytes.Length;
            }

            internal void Release()
            {
                Assert.False(shared || released);
                released = true;
            }
        }

        private bool ShouldFault => faultAfterPublish;
    }

    private sealed class Clock(DateTimeOffset start) : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record ReadyHost(object Host, object Router, object Route, Worker Worker) : IAsyncDisposable
    {
        internal async Task<string> Submit(Request request)
        {
            var dispatcher = (IActorDispatcher)Call(Router, "ForSubmission", Submission, Route)!;
            var receipt = await FilesystemRetry.submit(dispatcher, request);
            return Assert.IsType<Guid>(Property(receipt, "InvocationId")).ToString("D");
        }

        public async ValueTask DisposeAsync()
        {
            var stop = (Task)Call(Host, "StopAsync")!;
            await stop.WaitAsync(Wait);
            Assert.False(Assert.IsType<bool>(Property(Property(stop, "Result")!, "CleanupFailed")));
        }
    }

    // Like the other SQLite execution fixtures, access the checked host and its
    // private recipe, codecs and resource types through the existing test seam.
    private static async Task<ReadyHost> OpenHost(ActorSqliteTargetedIntake intake, Provider provider, string root)
    {
        var inputFactory = For<Request>("TargetedJsonContract`1").GetMethod("InputRecord", Static)!;
        var materialize = Adapt(inputFactory.GetParameters()[3].ParameterType,
            (_, args) => new Request((string)Call(args[0]!, "ValueAt", 0)!, (string)Call(args[0]!, "ValueAt", 1)!));
        var input = Invoke(inputFactory, null, "filesystem-input", Schema(("name", "String"), ("contents", "String")),
            (Func<Request, object?[]>)(request => [request.name, request.contents]), materialize)!;
        var outputFactory = For<WriteResult>("TargetedJsonContract`1").GetMethod("Record", Static)!;
        var output = Invoke(outputFactory, null, "filesystem-result", Schema(("bytes", "Integer")),
            (Func<WriteResult, object?[]>)(result => [result.bytes]))!;
        var route = Construct(CoreType("TargetedIntakeRoute`2").MakeGenericType(typeof(Request), typeof(WriteResult)),
            "FilesystemRetry.Writer", Target, Selected, input, output);
        var router = Construct(CoreType("CheckedTargetedDispatcher`2").MakeGenericType(typeof(Request), typeof(WriteResult)),
            App, route, intake);

        var host = Construct(ForHost("CheckedApplicationHost`3"));
        var start = host.GetType().GetMethod("StartAsync", Instance)!.MakeGenericMethod(typeof(Provider));
        var parameters = start.GetParameters();
        var configure = Adapt(parameters[1].ParameterType, (_, args) => Declare((Provider)args[0]!));
        var open = Adapt(parameters[5].ParameterType, (returns, args) =>
        {
            ((CancellationToken)args[2]!).ThrowIfCancellationRequested();
            return Construct(returns, ((Provider)args[0]!).Open((string)Call(args[1]!, "ValueAt", 0)!));
        });
        var startup = (Task)Invoke(start, host, provider, configure, Configuration(root), "default",
            Array.Empty<KeyValuePair<string, string>>(), open, CancellationToken.None, router)!;
        await startup.WaitAsync(Wait);
        Assert.Null(Property(startup, "Result"));
        return new(host, router, route, (Worker)Construct(typeof(Worker), host, intake, TimeSpan.FromSeconds(30)));
    }

    private static object Declare(Provider provider)
    {
        var config = new __DSharp_Hosting.ApplicationConfig();
        FilesystemRetry.configure(config, provider);
        var generated = config.GetDeclaration<Files, Request, WriteResult>();
        var recipe = generated.Recipe;
        var declaration = Construct(ForHost("CheckedHostDeclaration`3"), recipe.Target, recipe.ResourceInterface,
            generated.Provider, recipe.RequiresDispatcher, recipe.CreateActor, recipe.InvokeHandle);
        var acquire = declaration.GetType().GetProperty("AcquireAttemptResource", Instance)!;
        acquire.SetValue(declaration, Adapt(acquire.PropertyType,
            (_, args) => provider.Acquire((Provider.Binding)args[0]!, args[1]!, (CancellationToken)args[2]!)));
        return declaration;
    }

    private static object Configuration(string root)
    {
        var constructor = CoreType("ConfigurationRegistration").GetConstructors(Instance).Single();
        var parameters = constructor.GetParameters();
        var profileType = parameters[1].ParameterType.GenericTypeArguments[0];
        var profiles = Array.CreateInstance(profileType, 1);
        profiles.SetValue(Construct(profileType, "default", null), 0);
        var bindings = Array.CreateInstance(parameters[2].ParameterType.GenericTypeArguments[0], 0);
        var defaults = (ReadOnlyMemory<byte>)JsonSerializer.SerializeToUtf8Bytes(new { root });
        var settings = Expression.New(constructor,
            Expression.Constant(Schema(("root", "String"))),
            Expression.Convert(Expression.Constant(profiles), parameters[1].ParameterType),
            Expression.Convert(Expression.Constant(bindings), parameters[2].ParameterType),
            Expression.Default(parameters[3].ParameterType),
            Expression.Convert(Expression.Constant(defaults), parameters[4].ParameterType),
            Expression.Default(parameters[5].ParameterType));
        return Expression.Lambda<Func<object>>(settings).Compile()();
    }

    private static object Schema(params (string Name, string Kind)[] definitions)
    {
        var fieldType = CoreType("JsonRecordField");
        var kind = CoreType("JsonRecordFieldKind");
        var fields = Array.CreateInstance(fieldType, definitions.Length);
        for (var i = 0; i < definitions.Length; i++)
            fields.SetValue(Construct(fieldType, definitions[i].Name, Enum.Parse(kind, definitions[i].Kind), false, null, null), i);
        return Construct(CoreType("JsonScalarRecordSchema"), fields);
    }

    private const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Static;
    private static Type CoreType(string name) => typeof(IActorDispatcher).Assembly.GetType("DSharp.Runtime." + name, throwOnError: true)!;
    private static Type For<T>(string name) => CoreType(name).MakeGenericType(typeof(T));
    private static Type ForHost(string name) => CoreType(name).MakeGenericType(typeof(Files), typeof(Request), typeof(WriteResult));
    private static object Construct(Type type, params object?[] args) => Activator.CreateInstance(type, Instance, null, args, null)!;
    private static object? Property(object instance, string name) => instance.GetType().GetProperty(name, Instance)!.GetValue(instance);
    private static object? Call(object instance, string name, params object?[] args) =>
        Invoke(instance.GetType().GetMethod(name, Instance)!, instance, args);

    private static object? Invoke(MethodInfo method, object? instance, params object?[] args)
    {
        try { return method.Invoke(instance, args); }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private static Delegate Adapt(Type signature, Func<Type, object?[], object?> call)
    {
        var invoke = signature.GetMethod("Invoke")!;
        var parameters = invoke.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType, parameter.Name)).ToArray();
        var arguments = Expression.NewArrayInit(typeof(object), parameters.Select(parameter => Expression.Convert(parameter, typeof(object))));
        var body = Expression.Invoke(Expression.Constant(call), Expression.Constant(invoke.ReturnType, typeof(Type)), arguments);
        return Expression.Lambda(signature, Expression.Convert(body, invoke.ReturnType), parameters).Compile();
    }
}
