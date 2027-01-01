using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqlitePublicationIntakeTests
{
    private const string App = "publication-test";
    private const string ChildDirectory = "DSHARP_SQLITE_PUBLICATION_CHILD_DIRECTORY";
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);
    private static readonly Assembly Runtime = typeof(DSharp.Runtime.IActorDispatcher).Assembly;

    [Fact]
    public void RetainsAnEmptyPublicationAndRecoversItsIdentityBeforeRouting()
    {
        using var file = new ActorFile();
        var id = Guid.NewGuid();
        Assert.Equal("Absent", Kind(Probe(file.Open(), Request())));
        AssertReceipt(Accept(file.Open(), Request(), id, () => Intents()), "Created", id);
        AssertReceipt(Probe(file.Open(), Request()), "Existing", id);
        AssertReceipt(Accept(file.Open(), Request(), Guid.Empty, RoutingMustNotRun), "Existing", id);
        AssertCounts(file, publications: 1, intents: 0);
    }

    [Fact]
    public void ReopensTheOriginalBytesAndFrozenPinsBeforeConsultingChangedRoutes()
    {
        using var file = new ActorFile();
        var id = Guid.NewGuid();
        byte[] payload = [2, 3];
        var request = Request(payload: payload);
        var batch = FrozenIntents();
        AssertReceipt(Accept(file.Open(), request, id, () => batch), "Created", id, "audit/audit.special", "notice/notice.default");
        payload[0] = 99;
        batch.SetValue(Intent("different", "different.default"), 0);

        var retained = Accept(file.Open(), Request(payload: [2, 3]), Guid.NewGuid(), RoutingMustNotRun);
        AssertReceipt(retained, "Existing", id, "audit/audit.special", "notice/notice.default");
        Assert.Equal("audit-public", ActorSqlitePublicationReader.ReadDelivery(file.Database, App, id.ToString("D"), "audit")!.RequestedActorId);
        var storedRequest = Property(Property(retained, "Record")!, "Request")!;
        Assert.Equal(new byte[] { 2, 3 }, Assert.IsType<byte[]>(Property(storedRequest, "Payload")));
        AssertCounts(file, publications: 1, intents: 2);
    }

    [Fact]
    public void DistinguishesByteCrossKindAndPublicationIdentityConflicts()
    {
        using var file = new ActorFile();
        var id = Guid.NewGuid();
        AssertReceipt(Accept(file.Open(), Request(), id, FrozenIntents), "Created", id, "audit/audit.special", "notice/notice.default");
        foreach (var conflict in new[] { Request(payload: [99]), Request(contract: [99]), Request(options: [99]) })
        {
            Assert.Equal("Conflict", Kind(Probe(file.Open(), conflict)));
            Assert.Equal("Conflict", Kind(Accept(file.Open(), conflict, Guid.NewGuid(), RoutingMustNotRun)));
        }

        var fresh = Request("fresh");
        Assert.Equal("PublicationIdCollision", Kind(Accept(file.Open(), fresh, id, FrozenIntents)));
        Assert.Equal("Absent", Kind(Probe(file.Open(), fresh)));
        file.Execute("""
            INSERT INTO actor_submissions VALUES ('publication-test', 'targeted', 'targeted', x'01', x'02', x'')
            """);
        Assert.Equal("Conflict", Kind(Probe(file.Open(), Request("targeted"))));
        Assert.Equal("Conflict", Kind(Accept(file.Open(), Request("targeted"), Guid.NewGuid(), RoutingMustNotRun)));
        Assert.Equal(2, file.Count("actor_submissions"));
        Assert.Equal(1, file.Count("actor_publications"));
        Assert.Equal(2, file.Count("actor_deliveries"));
    }

    [Fact]
    public void RejectsInvalidRoutingAndRollsBackAnEarlierIntentAfterALaterInsertFails()
    {
        using var file = new ActorFile();
        var request = Request();
        var id = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => Accept(file.Open(), request, id,
            () => Intents(Intent("duplicate", "notice.one"), Intent("duplicate", "notice.two"))));
        Assert.Throws<ArgumentException>(() => Accept(file.Open(), request, id,
            () => Intents(Intent("invalid", ""))));
        Assert.Throws<ArgumentException>(() => Probe(file.Open(), Request(app: "other")));
        AssertCounts(file, publications: 0, intents: 0);

        file.Execute("""
            CREATE TRIGGER reject_notice BEFORE INSERT ON actor_deliveries
            WHEN NEW.subscription_id = 'notice'
            BEGIN SELECT RAISE(ABORT, 'fixture intent failure'); END;
            """);
        Assert.Equal(19, Assert.Throws<SqliteException>(() => Accept(file.Open(), request, id, FrozenIntents)).SqliteErrorCode);
        AssertCounts(file, publications: 0, intents: 0);
        Assert.Equal("Absent", Kind(Probe(file.Open(), request)));

        file.Execute("DROP TRIGGER reject_notice");
        AssertReceipt(Accept(file.Open(), request, id, FrozenIntents), "Created", id, "audit/audit.special", "notice/notice.default");
        AssertCounts(file, publications: 1, intents: 2);
    }

    [Fact]
    public async Task CompetingWritersReturnOneFrozenSetAndReceipt()
    {
        using var file = new ActorFile();
        using var routed = new Barrier(2);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        object Submit(Guid id, string selected) => Accept(file.Open(), Request(), id, () =>
        {
            Assert.True(routed.SignalAndWait(Deadline));
            return Intents(Intent("notice", selected));
        });

        var results = await Task.WhenAll(
            Task.Run(() => Submit(first, "notice.first")), Task.Run(() => Submit(second, "notice.second")));
        var winnerIndex = Kind(results[0]) == "Created" ? 0 : 1;
        var (id, pin) = winnerIndex == 0 ? (first, "notice.first") : (second, "notice.second");
        AssertReceipt(results[winnerIndex], "Created", id, "notice/" + pin);
        AssertReceipt(results[1 - winnerIndex], "Existing", id, "notice/" + pin);
        AssertCounts(file, publications: 1, intents: 1);
    }

    [Fact]
    public void ACommittedCompetitorWinsEvenWhenTheLosingSelectorThrows()
    {
        using var file = new ActorFile();
        var id = Guid.NewGuid();
        var result = Accept(file.Open(), Request(), Guid.NewGuid(), () =>
        {
            AssertReceipt(Accept(file.Open(), Request(), id, FrozenIntents), "Created", id, "audit/audit.special", "notice/notice.default");
            throw new InvalidOperationException("The old registry rejected the route.");
        });
        AssertReceipt(result, "Existing", id, "audit/audit.special", "notice/notice.default");
        AssertCounts(file, publications: 1, intents: 2);
    }

    [Fact]
    public void AnAcknowledgementFailureCanBeReconciledWithTheSameSubmission()
    {
        using var file = new ActorFile();
        var id = Guid.NewGuid();
        var original = new IOException("Fixture lost the acknowledgement.");
        var failure = Assert.Throws<ActorSqlitePublicationUncertainException>(() =>
            Accept(new(file.Database, App, afterCommit: () => throw original), Request(), id, FrozenIntents));
        Assert.Same(original, failure.InnerException);
        AssertReceipt(Accept(file.Open(), Request(), Guid.NewGuid(), RoutingMustNotRun), "Existing", id,
            "audit/audit.special", "notice/notice.default");
        AssertCounts(file, publications: 1, intents: 2);
    }

    [Fact]
    public Task ProcessDeathBeforeCommitLeavesNoPublication() => StopWriter(afterCommit: false);

    [Fact]
    public Task ProcessDeathAfterCommitRetainsTheCompletePublication() => StopWriter(afterCommit: true);

    private static async Task StopWriter(bool afterCommit)
    {
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } childPath)
        {
            var childId = Guid.Parse(File.ReadAllText(Path.Combine(childPath, "id")));
            void Pause()
            {
                File.WriteAllText(Path.Combine(childPath, "paused"), "ready");
                using var parentSignal = new ManualResetEventSlim();
                Assert.True(parentSignal.Wait(TimeSpan.FromSeconds(50)), "Parent did not stop the SQLite writer.");
            }
            var writer = new ActorSqlitePublicationIntake(Path.Combine(childPath, "actors.db"), App,
                beforeCommit: afterCommit ? null : Pause, afterCommit: afterCommit ? Pause : null);
            Accept(writer, Request(), childId, FrozenIntents);
            throw new InvalidOperationException("The writer returned an acknowledgement before the parent stopped it.");
        }

        using var file = new ActorFile();
        var id = Guid.NewGuid();
        File.WriteAllText(Path.Combine(file.DirectoryPath, "id"), id.ToString("D"));
        var name = afterCommit ? nameof(ProcessDeathAfterCommitRetainsTheCompletePublication) :
            nameof(ProcessDeathBeforeCommitLeavesNoPublication);
        var current = typeof(ActorSqlitePublicationIntakeTests);
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "vstest", current.Assembly.Location, $"--TestCaseFilter:FullyQualifiedName={current.FullName}.{name}" }
        };
        start.Environment[ChildDirectory] = file.DirectoryPath;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        var marker = Path.Combine(file.DirectoryPath, "paused");
        try
        {
            var elapsed = Stopwatch.StartNew();
            while (!File.Exists(marker) && !process.HasExited && elapsed.Elapsed < Deadline)
                await Task.Delay(20);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync().WaitAsync(Deadline);
        }
        Assert.True(File.Exists(marker), await stdout + await stderr);
        AssertCounts(file, publications: afterCommit ? 1 : 0, intents: afterCommit ? 2 : 0);

        if (afterCommit)
        {
            AssertReceipt(Accept(file.Open(), Request(), Guid.NewGuid(), RoutingMustNotRun), "Existing", id,
                "audit/audit.special", "notice/notice.default");
            AssertCounts(file, publications: 1, intents: 2);
        }
        else
        {
            Assert.Equal("Absent", Kind(Probe(file.Open(), Request())));
            AssertReceipt(Accept(file.Open(), Request(), id, () => Intents(Intent("notice", "notice.replacement"))),
                "Created", id, "notice/notice.replacement");
            AssertCounts(file, publications: 1, intents: 1);
        }
    }

    private static Array RoutingMustNotRun() => throw new InvalidOperationException("The retained request already has a frozen route.");

    private static Array FrozenIntents() => Intents(Intent("notice", "notice.default"), Intent("audit", "audit.special"));

    private static Array Intents(params object[] intents)
    {
        var array = Array.CreateInstance(RuntimeType("PublicationIntent"), intents.Length);
        intents.CopyTo(array, 0);
        return array;
    }

    private static object Intent(string subscription, string selected) =>
        Activator.CreateInstance(RuntimeType("PublicationIntent"), subscription, subscription + "-public", selected)!;

    private static object Request(string submission = "request", byte[]? payload = null, byte[]? contract = null,
        byte[]? options = null, string app = App) =>
        Activator.CreateInstance(RuntimeType("PublicationRequest"), app, submission, payload ?? [2], contract ?? [1], options ?? [])!;

    private static object Probe(ActorSqlitePublicationIntake intake, object request) => Call(intake, "Probe", request);

    private static object Accept(ActorSqlitePublicationIntake intake, object request, Guid id, Func<Array> select)
    {
        var factory = typeof(ActorSqlitePublicationIntakeTests).GetMethod(nameof(Connect), Members)!;
        var callback = factory.MakeGenericMethod(RuntimeType("PublicationIntent")).Invoke(null, [select]);
        return Call(intake, "Accept", request, id, callback);
    }

    private static Func<T[]> Connect<T>(Func<Array> select) => () => (T[])select();

    private static Type RuntimeType(string name) => Runtime.GetType("DSharp.Runtime." + name, throwOnError: true)!;

    private static object Call(object instance, string name, params object?[] args)
    {
        try { return instance.GetType().GetMethod(name, Members)!.Invoke(instance, args)!; }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    private static object? Property(object instance, string name) =>
        instance.GetType().GetProperty(name, Members)!.GetValue(instance);

    private static string Kind(object result) => Property(result, "Kind")!.ToString()!;

    private static void AssertReceipt(object result, string kind, Guid id, params string[] choices)
    {
        Assert.Equal(kind, Kind(result));
        var record = Property(result, "Record")!;
        Assert.Equal(id, Assert.IsType<Guid>(Property(record, "PublicationId")));
        var intents = Assert.IsAssignableFrom<IEnumerable>(Property(record, "Intents")).Cast<object>();
        Assert.Equal(choices, intents.Select(intent => Property(intent, "SubscriptionId") + "/" + Property(intent, "SelectedImplementation")));
    }

    private static void AssertCounts(ActorFile file, int publications, int intents)
    {
        Assert.Equal(publications, file.Count("actor_submissions"));
        Assert.Equal(publications, file.Count("actor_publications"));
        Assert.Equal(intents, file.Count("actor_deliveries"));
        Assert.Equal(0, file.Count("actor_invocations"));
    }

    private sealed class ActorFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-publication-intake-");
        internal string DirectoryPath => directory.FullName;
        internal string Database => Path.Combine(DirectoryPath, "actors.db");
        internal ActorFile() => ActorSqliteDatabase.OpenAndBind(Database, App).Dispose();
        internal ActorSqlitePublicationIntake Open() => new(Database, App);
        internal long Count(string table) => Run("SELECT count(*) FROM " + table, command => Assert.IsType<long>(command.ExecuteScalar()));
        internal void Execute(string sql) => Run(sql, command => command.ExecuteNonQuery());

        private T Run<T>(string sql, Func<SqliteCommand, T> execute)
        {
            using var db = ActorSqliteDatabase.OpenBound(Database, App);
            using var command = db.CreateCommand();
            command.CommandText = sql;
            return execute(command);
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
