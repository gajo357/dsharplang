using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests;

public sealed class ActorSqliteTargetedPolicyReadinessTests
{
    private const string App = "retry-policy-readiness";
    private const string Read = "stable-read";
    private const string Describe = "stable-describe";
    private const string SharedImplementation = "shared-v1";
    private static readonly ActorSqliteRetryPolicy Original = new(2, TimeSpan.FromSeconds(5), true);
    private static readonly ActorSqliteRetryPolicy Replacement = new(4, TimeSpan.FromSeconds(9), false);
    private static readonly IReadOnlySet<string> PublicTargets = new HashSet<string>([Read, Describe], StringComparer.Ordinal);

    [Theory]
    [InlineData("stable-descrbe")]
    [InlineData("Stable-Describe")]
    [InlineData("Module.Describe")]
    [InlineData(SharedImplementation)]
    public void RejectsAnUnknownTargetBeforeUpgradingSQLite(string target)
    {
        using var store = new StoreFile();
        var intake = store.Open(new Dictionary<string, ActorSqliteRetryPolicy> { [Describe] = Original, [target] = Replacement });
        var failure = Assert.Throws<InvalidOperationException>(() => intake.ValidateReady(App, PublicTargets));
        Assert.Equal("A retry policy must reference a registered public target.", failure.Message);
        Assert.Equal(4L, store.Version());
    }

    [Fact]
    public void KeepsOptionalPoliciesScopedToTheirPublicTargetAndAcceptedInvocation()
    {
        using var store = new StoreFile();
        var first = store.Open(new Dictionary<string, ActorSqliteRetryPolicy> { [Describe] = Original });
        first.ValidateReady(App, PublicTargets);
        var describe = Submit(first, "describe-1", Describe);
        var read = Submit(first, "read-1", Read);
        Assert.Equal(Original, store.ReadPolicy(describe));
        Assert.Null(store.ReadPolicy(read));

        var reopened = store.Open(new Dictionary<string, ActorSqliteRetryPolicy> { [Read] = Replacement });
        reopened.ValidateReady(App, PublicTargets);
        Assert.Equal(describe, Submit(reopened, "describe-1", Describe, MustNotSelect));
        Assert.Equal(read, Submit(reopened, "read-1", Read, MustNotSelect));
        Assert.Equal(Original, store.ReadPolicy(describe));
        Assert.Null(store.ReadPolicy(read));
        Assert.Null(store.ReadPolicy(Submit(reopened, "describe-2", Describe)));
        Assert.Equal(Replacement, store.ReadPolicy(Submit(reopened, "read-2", Read)));
    }

    private static Guid Submit(ActorSqliteTargetedIntake intake, string submission, string target, Func<string?>? select = null)
    {
        // The SQLite provider owns access to the internal core request types.
        var runtime = typeof(IActorDispatcher).Assembly;
        var operation = Enum.Parse(runtime.GetType("DSharp.Runtime.TargetedOperation", throwOnError: true)!, "Dispatch");
        var request = Activator.CreateInstance(runtime.GetType("DSharp.Runtime.TargetedRequest", throwOnError: true)!,
            App, submission, operation, target, "{}"u8.ToArray(), new byte[] { 1 }, Array.Empty<byte>(), null, null);
        Func<string?> selectImplementation = select ?? (() => SharedImplementation);
        return Assert.IsType<Guid>(typeof(ActorSqliteTargetedIntake).GetMethod(nameof(ActorSqliteTargetedIntake.Accept))!
            .Invoke(intake, [request, selectImplementation, null]));
    }

    private static string MustNotSelect() => throw new InvalidOperationException("Retained work must preserve its selection.");

    private sealed class StoreFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-retry-target-validation-");
        private readonly string path;

        internal StoreFile()
        {
            path = Path.Combine(directory.FullName, "runtime.db");
            using var database = ActorSqliteDatabase.OpenAndBind(path, App);
        }

        internal ActorSqliteTargetedIntake Open(IReadOnlyDictionary<string, ActorSqliteRetryPolicy> policies) =>
            new(path, App, TimeSpan.FromDays(1), retryPolicies: policies);

        internal long Version()
        {
            using var database = ActorSqliteDatabase.OpenBound(path, App);
            using var command = database.CreateCommand();
            command.CommandText = "PRAGMA user_version";
            return Assert.IsType<long>(command.ExecuteScalar());
        }

        internal ActorSqliteRetryPolicy? ReadPolicy(Guid invocation)
        {
            using var database = ActorSqliteDatabase.OpenBound(path, App);
            using var command = database.CreateCommand();
            command.Parameters.AddWithValue("$app", App);
            command.Parameters.AddWithValue("$invocation", invocation.ToString("D"));
            return ActorSqliteRetryStore.Read(command);
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
