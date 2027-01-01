using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqlitePublicationOutcomeTests
{
    private const string App = "publication-outcomes";
    private const string Submission = "stable-submission";
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly Assembly Runtime = typeof(IActorDispatcher).Assembly;
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(5);
    private static readonly Guid Publication = Guid.Parse("ba8543dd-5cad-4e28-9d39-3da66179b789");
    private static readonly byte[] Input = "{}"u8.ToArray();
    private static readonly byte[] InputContract = "publication-input"u8.ToArray();

    [Fact]
    public void FaultAndBusinessErrorRemainIndependentOfEachOtherAndTheReceipt()
    {
        using var file = new BoundFile();
        var (audit, send) = file.AcceptAndExpand();
        var owner = file.Open().OpenPublicationOwnership(Period);
        var failed = Assert.IsType<ActorSqliteClaim>(owner.Claim(audit));
        var result = BusinessError(out var contract);
        Assert.True(ReportFault(owner, failed.Lease));

        var reopened = file.Open().OpenPublicationOwnership(Period);
        Assert.Null(reopened.Claim(audit));
        var completed = Assert.IsType<ActorSqliteClaim>(reopened.Claim(send));
        Assert.True(Complete(reopened, completed.Lease, contract, result));

        var reader = file.Open().OpenPublicationOwnership(Period);
        var failedExit = Assert.IsType<ActorSqliteAttemptExit>(reader.ReadExit(failed.Lease));
        AssertDetached(failedExit.Work, "audit");
        Assert.Equal(ActorSqliteExitDisposition.Failed, failedExit.Disposition);
        Assert.Null(Property(failedExit, "Completion"));
        var report = Property(failedExit, "Fault");
        Assert.NotNull(report);
        Assert.Null(Property(report, "OriginInvocationId"));
        var primary = Property(report, "Primary");
        Assert.NotNull(primary);
        Assert.Equal("transient_handle", Property(primary, "Classification"));
        Assert.Empty(Bytes(primary, "Diagnostic"));
        Assert.Empty(Bytes(primary, "Metadata"));

        var successExit = Assert.IsType<ActorSqliteAttemptExit>(reader.ReadExit(completed.Lease));
        AssertDetached(successExit.Work, "send");
        Assert.Equal(ActorSqliteExitDisposition.Completed, successExit.Disposition);
        Assert.Null(Property(successExit, "Fault"));
        AssertResult(successExit, contract, """{"case":"Error","value":{"reason":"declined"}}""");
        Assert.Null(reader.Claim(send));
        Assert.Equal(Publication, file.RetryAcceptance());
    }

    [Fact]
    public void ExpiredAndCrossSourceOwnersCannotWriteOrReadDeliveryExits()
    {
        using var file = new BoundFile();
        var (audit, _) = file.AcceptAndExpand();
        var store = file.Open();
        var owner = store.OpenPublicationOwnership(Period);
        var targeted = store.OpenOwnership(Period);
        var contract = Scalar();
        var targetedLease = Assert.IsType<ActorSqliteClaim>(targeted.Claim(file.AcceptTargeted(contract))).Lease;
        var first = Assert.IsType<ActorSqliteClaim>(owner.Claim(audit)).Lease;
        Assert.False(Complete(owner, targetedLease, contract, 1));
        Assert.False(ReportFault(owner, targetedLease));
        Assert.False(Complete(targeted, first, contract, 2));
        Assert.Equal(first, owner.ObserveRunning(audit));

        file.Time.Now = new DateTimeOffset(first.UntilUtcTicks, TimeSpan.Zero);
        Assert.False(Complete(owner, first, contract, 3));
        Assert.False(ReportFault(owner, first));
        Assert.True(owner.RecoverExpired(first, TimeSpan.Zero));
        var replacement = Assert.IsType<ActorSqliteClaim>(owner.Claim(audit)).Lease;
        Assert.False(Complete(owner, first, contract, 4));
        Assert.False(ReportFault(owner, first));
        Assert.True(Complete(owner, replacement, contract, 5));
        Assert.Null(owner.ReadExit(first));
        Assert.Null(targeted.ReadExit(replacement));
        AssertResult(Assert.IsType<ActorSqliteAttemptExit>(owner.ReadExit(replacement)), contract, "5");

        // Independently prove that a real targeted exit is invisible to the delivery entry.
        Assert.True(targeted.RecoverExpired(targetedLease, TimeSpan.Zero));
        var currentTarget = Assert.IsType<ActorSqliteClaim>(targeted.Claim(targetedLease.InvocationId)).Lease;
        Assert.True(Complete(targeted, currentTarget, contract, 6));
        Assert.Null(owner.ReadExit(currentTarget));
        AssertResult(Assert.IsType<ActorSqliteAttemptExit>(targeted.ReadExit(currentTarget)), contract, "6");
    }

    [Fact]
    public void LostOutcomeAcknowledgementCanBeReconciledAfterReopen()
    {
        using var file = new BoundFile();
        var (audit, _) = file.AcceptAndExpand();
        var writer = new ActorSqlitePublicationOwnership(file.Database, App, Period, file.Time,
            afterOutcomeCommit: () => throw new IOException("The caller lost the outcome response."));
        var lease = Assert.IsType<ActorSqliteClaim>(writer.Claim(audit)).Lease;
        var contract = Scalar();
        var lost = Assert.Throws<ActorSqliteOutcomeUncertainException>(() => Complete(writer, lease, contract, 7));
        Assert.Equal(lease, lost.Lease);

        var reopened = file.Open().OpenPublicationOwnership(Period);
        Assert.Null(reopened.ReadExit(lease with { Token = "another-owner" }));
        Assert.False(Complete(reopened, lost.Lease, contract, 8));
        Assert.False(ReportFault(reopened, lost.Lease));
        var retained = Assert.IsType<ActorSqliteAttemptExit>(reopened.ReadExit(lost.Lease));
        Assert.Equal(ActorSqliteExitDisposition.Completed, retained.Disposition);
        AssertResult(retained, contract, "7");
        Assert.Equal(Publication, file.RetryAcceptance());
    }

    private static void AssertDetached(ActorSqlitePinnedWork work, string subscription)
    {
        Assert.Equal(Publication.ToString("D"), work.PublicationId);
        Assert.Equal(subscription, work.SubscriptionId);
        Assert.Equal(subscription + "-implementation", work.SelectedActorId);
        Assert.Equal(Input, work.Payload);
        Assert.Equal(InputContract, work.Contract);
        Assert.Null(work.ParentInvocationId);
        Assert.Null(work.ParentAttemptId);
    }

    private static void AssertResult(ActorSqliteAttemptExit exit, object contract, string expected)
    {
        var completion = Property(exit, "Completion");
        Assert.NotNull(completion);
        Assert.Equal(expected, Encoding.UTF8.GetString(Bytes(completion, "Payload")));
        Assert.Equal(Metadata(contract), Bytes(completion, "ContractMetadata"));
    }

    // The core DTOs and codecs are internal to their assembly.
    private static object Scalar() =>
        RuntimeType("TargetedJsonContract`1").MakeGenericType(typeof(int)).GetMethod("Scalar", Static)!
            .Invoke(null, ["delivery-result", false])!;

    private static Answer BusinessError(out object contract)
    {
        var success = Schema("code", "Int64");
        var error = Schema("reason", "String");
        var record = RuntimeType("JsonScalarRecord");
        var projection = typeof(ActorSqlitePublicationOutcomeTests).GetMethod(nameof(Project), Static)!
            .MakeGenericMethod(record).CreateDelegate(
                typeof(Func<,>).MakeGenericType(typeof(Answer), typeof(ValueTuple<,>).MakeGenericType(typeof(bool), record)));
        contract = RuntimeType("TargetedJsonContract`1").MakeGenericType(typeof(Answer)).GetMethod("Result", Static)!
            .Invoke(null, ["delivery-business-result", success, error, projection])!;
        return new(record.GetMethod("Create", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!
            .Invoke(null, [error, new object[] { "declined" }, new[] { true }])!);
    }

    private static (bool, TRecord) Project<TRecord>(Answer answer) => (false, (TRecord)answer.Payload);

    private static object Schema(string name, string kind)
    {
        var fieldType = RuntimeType("JsonRecordField");
        var fields = Array.CreateInstance(fieldType, 1);
        fields.SetValue(Construct(fieldType, name, Enum.Parse(RuntimeType("JsonRecordFieldKind"), kind), false, null, null), 0);
        return Construct(RuntimeType("JsonScalarRecordSchema"), fields);
    }

    private static bool Complete<T>(object owner, ActorSqliteLease lease, object contract, T value) =>
        Assert.IsType<bool>(Invoke(owner.GetType().GetMethod("Complete", Instance)!.MakeGenericMethod(typeof(T)),
            owner, lease, contract, value));

    private static bool ReportFault(ActorSqlitePublicationOwnership owner, ActorSqliteLease lease)
    {
        var transient = Construct(RuntimeType("TransientActorExecutionException"));
        var attempt = Construct(RuntimeType("AttemptObservation`1").MakeGenericType(typeof(int)),
            false, 0, null, transient, null);
        return Assert.IsType<bool>(Invoke(typeof(ActorSqlitePublicationOwnership).GetMethod("ReportFault", Instance)!
            .MakeGenericMethod(typeof(int)), owner, lease, attempt));
    }

    private static byte[] Metadata(object contract) => Bytes(Property(contract, "Metadata")!, "Bytes");
    private static byte[] Bytes(object value, string property) => Assert.IsType<byte[]>(Property(value, property));
    private static object? Property(object value, string property) => value.GetType().GetProperty(property, Instance)!.GetValue(value);
    private static Type RuntimeType(string name) => Runtime.GetType("DSharp.Runtime." + name, throwOnError: true)!;
    private static object Construct(Type type, params object?[] args) =>
        Activator.CreateInstance(type, Instance, null, args, null)!;

    private static object? Invoke(MethodInfo method, object? owner, params object?[] args)
    {
        try { return method.Invoke(owner, args); }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private sealed record Answer(object Payload);

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 12, 24, 15, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class BoundFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-delivery-exits-");
        internal Clock Time { get; } = new();
        internal string Database => Path.Combine(directory.FullName, "actors.db");

        internal BoundFile() => ActorSqliteDatabase.OpenAndBind(Database, App).Dispose();

        internal ActorSqliteTargetedIntake Open() => new(Database, App, TimeSpan.FromDays(1), Time);

        internal (string Audit, string Send) AcceptAndExpand()
        {
            var result = Accept(Publication, retry: false);
            Assert.Equal("Created", Property(result, "Kind")!.ToString());
            var deliveries = Open().ExpandPendingPublications(2);
            Assert.Equal(2, deliveries.Count);
            return (deliveries[0].ToString("D"), deliveries[1].ToString("D"));
        }

        internal Guid RetryAcceptance()
        {
            var result = Accept(Guid.NewGuid(), retry: true);
            Assert.Equal("Existing", Property(result, "Kind")!.ToString());
            return Assert.IsType<Guid>(Property(Property(result, "Record")!, "PublicationId"));
        }

        private object Accept(Guid candidate, bool retry)
        {
            var request = Construct(RuntimeType("PublicationRequest"), App, Submission, Input, InputContract, Array.Empty<byte>());
            var intentType = RuntimeType("PublicationIntent");
            var intents = Array.CreateInstance(intentType, 2);
            intents.SetValue(Construct(intentType, "audit", "audit-target", "audit-implementation"), 0);
            intents.SetValue(Construct(intentType, "send", "send-target", "send-implementation"), 1);
            var selector = Invoke(typeof(BoundFile).GetMethod(nameof(Select), Static)!.MakeGenericMethod(intentType), null, intents, retry);
            var intake = new ActorSqlitePublicationIntake(Database, App);
            return Invoke(typeof(ActorSqlitePublicationIntake).GetMethod("Accept", Instance)!, intake, request, candidate, selector)!;
        }

        private static Func<T[]> Select<T>(T[] intents, bool retry) =>
            () => retry ? throw new InvalidOperationException("A retained acceptance must not reselect recipients.") : intents;

        internal string AcceptTargeted(object contract)
        {
            var operation = Enum.Parse(RuntimeType("TargetedOperation"), "Dispatch");
            var metadata = JsonSerializer.SerializeToUtf8Bytes(new[] { InputContract, Metadata(contract) });
            var request = Construct(RuntimeType("TargetedRequest"), App, "targeted", operation, "target",
                Input, metadata, Array.Empty<byte>(), null, null);
            Func<string?> select = static () => "implementation";
            return Assert.IsType<Guid>(Invoke(typeof(ActorSqliteTargetedIntake).GetMethod("Accept")!, Open(),
                request, select, null)).ToString("D");
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
