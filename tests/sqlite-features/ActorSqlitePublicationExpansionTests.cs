using System.Diagnostics;
using System.Reflection;
using DSharp.Runtime.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqlitePublicationExpansionTests
{
    private const string App = "publication-expansion-test";
    private const string ChildDirectory = "DSHARP_SQLITE_EXPANSION_CHILD_DIRECTORY";
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    [Fact]
    public void ReopensAfterPartialExpansionAndRetainsFrozenInputAndPins()
    {
        using var file = new ActorFile();
        var publication = file.Accept("notice", "audit");
        var expansion = file.Open();
        Assert.Equal(new[] { "audit" }, expansion.ReadPending(publication, 1));
        Assert.Equal(new[] { "audit", "notice" }, expansion.ReadPending(publication, 2));

        var first = Assert.IsType<Guid>(expansion.Expand(publication, "audit"));
        var reopened = file.Open();
        Assert.Equal(new[] { "notice" }, reopened.ReadPending(publication, 10));
        Assert.Equal(first, reopened.Expand(publication, "audit"));
        var second = Assert.IsType<Guid>(reopened.Expand(publication, "notice"));

        Assert.NotEqual(first, second);
        Assert.Empty(reopened.ReadPending(publication, 10));
        AssertPinnedWork(file, publication, "audit", first);
        AssertPinnedWork(file, publication, "notice", second);
        AssertCounts(file, invocations: 2);
        Assert.Equal(1L, file.Scalar("SELECT count(*) FROM actor_submissions"));
    }

    [Fact]
    public async Task CompetingWorkersReuseOneInvocationForTheSamePair()
    {
        using var file = new ActorFile();
        var publication = file.Accept("notice");
        using var ready = new Barrier(2);
        Task<Guid?> Expand() => Task.Run(() =>
        {
            var expansion = file.Open();
            Assert.Equal(new[] { "notice" }, expansion.ReadPending(publication, 1));
            Assert.True(ready.SignalAndWait(Deadline));
            return expansion.Expand(publication, "notice");
        });

        var ids = await Task.WhenAll(Expand(), Expand());
        var id = Assert.IsType<Guid>(ids[0]);
        Assert.Equal(id, ids[1]);
        AssertPinnedWork(file, publication, "notice", id);
        AssertCounts(file, invocations: 1);
    }

    [Fact]
    public void EmptyAndMissingPairsDoNotInsertWork()
    {
        using var file = new ActorFile();
        var empty = file.Accept();
        var missing = Guid.NewGuid();
        var expansion = file.Open();
        Assert.NotNull(ActorSqlitePublicationReader.ReadPublication(file.Database, App, empty.ToString("D")));
        Assert.Empty(expansion.ReadPending(empty, 10));
        Assert.Empty(expansion.ReadPending(missing, 10));
        Assert.Null(expansion.Expand(empty, "notice"));
        Assert.Null(expansion.Expand(missing, "notice"));
        Assert.Throws<ArgumentOutOfRangeException>(() => expansion.ReadPending(empty, 0));
        AssertCounts(file, invocations: 0);
    }

    [Fact]
    public void AFailedLifecycleInsertRollsBackTheInvocationAndLeavesThePairPending()
    {
        using var file = new ActorFile();
        var publication = file.Accept("notice");
        file.Execute("""
            CREATE TRIGGER reject_expansion BEFORE INSERT ON actor_invocation_lifecycle
            BEGIN SELECT RAISE(ABORT, 'fixture lifecycle failure'); END;
            """);
        Assert.Throws<SqliteException>(() => file.Open().Expand(publication, "notice"));
        AssertCounts(file, invocations: 0);
        Assert.Equal(new[] { "notice" }, file.Open().ReadPending(publication, 10));

        file.Execute("DROP TRIGGER reject_expansion");
        Assert.NotNull(file.Open().Expand(publication, "notice"));
        AssertCounts(file, invocations: 1);
    }

    [Fact]
    public Task InterruptedWriterBeforeCommitLeavesThePairPending() => StopWriter(afterCommit: false);

    [Fact]
    public Task InterruptedWriterAfterCommitRetainsTheInvocation() => StopWriter(afterCommit: true);

    private static async Task StopWriter(bool afterCommit)
    {
        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } childPath)
        {
            var childId = Guid.Parse(File.ReadAllText(Path.Combine(childPath, "publication")));
            void Pause()
            {
                File.WriteAllText(Path.Combine(childPath, "paused"), "ready");
                using var signal = new ManualResetEventSlim();
                Assert.True(signal.Wait(TimeSpan.FromSeconds(50)), "Parent did not stop the writer.");
            }

            var expansion = new ActorSqlitePublicationExpansion(Path.Combine(childPath, "actors.db"), App,
                beforeCommit: afterCommit ? null : Pause, afterCommit: afterCommit ? Pause : null);
            expansion.Expand(childId, "notice");
            throw new InvalidOperationException("Expansion returned before the parent stopped the writer.");
        }

        using var file = new ActorFile();
        var publication = file.Accept("notice");
        File.WriteAllText(Path.Combine(file.DirectoryPath, "publication"), publication.ToString("D"));
        var fixture = typeof(ActorSqlitePublicationExpansionTests);
        var name = afterCommit ? nameof(InterruptedWriterAfterCommitRetainsTheInvocation)
            : nameof(InterruptedWriterBeforeCommitLeavesThePairPending);
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "vstest", fixture.Assembly.Location, $"--TestCaseFilter:FullyQualifiedName={fixture.FullName}.{name}" }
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
                await Task.Delay(25);
            if (!File.Exists(marker))
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(Deadline);
                Assert.Fail("The expansion writer did not reach its commit boundary. " + await stdout + await stderr);
            }
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync().WaitAsync(Deadline);
        }

        var reopened = file.Open();
        AssertCounts(file, invocations: afterCommit ? 1 : 0);
        var pending = afterCommit ? Array.Empty<string>() : new[] { "notice" };
        Assert.Equal(pending, reopened.ReadPending(publication, 10));
        var committedId = (string?)file.Scalar("SELECT invocation_id FROM actor_invocations");
        var recovered = Assert.IsType<Guid>(reopened.Expand(publication, "notice"));
        if (afterCommit) Assert.Equal(committedId, recovered.ToString("D"));
        AssertPinnedWork(file, publication, "notice", recovered);
        AssertCounts(file, invocations: 1);
    }

    private static void AssertPinnedWork(ActorFile file, Guid publication, string subscription, Guid invocation)
    {
        var work = ActorSqlitePinnedWorkReader.Read(file.Database, App, invocation.ToString("D"));
        Assert.NotNull(work);
        Assert.Equal(publication.ToString("D"), work.PublicationId);
        Assert.Equal(subscription, work.SubscriptionId);
        Assert.Equal(subscription + "-public", work.RequestedActorId);
        Assert.Equal(subscription + ".pinned", work.SelectedActorId);
        Assert.Equal("dispatch", work.Operation);
        Assert.Null(work.ParentInvocationId);
        Assert.Null(work.ParentAttemptId);
        Assert.Null(work.TargetKey);
        Assert.Equal(new byte[] { 10 }, work.Contract);
        Assert.Equal(new byte[] { 20, 30 }, work.Payload);
        Assert.Equal(new byte[] { 40 }, work.Options);
    }

    private static void AssertCounts(ActorFile file, int invocations)
    {
        Assert.Equal((long)invocations, file.Scalar("SELECT count(*) FROM actor_invocations"));
        Assert.Equal((long)invocations, file.Scalar("SELECT count(*) FROM actor_invocation_lifecycle WHERE state = 'eligible'"));
    }

    private sealed class ActorFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-publication-expansion-");
        internal string DirectoryPath => directory.FullName;
        internal string Database => Path.Combine(DirectoryPath, "actors.db");

        internal ActorFile() => ActorSqliteDatabase.OpenAndBind(Database, App).Dispose();
        internal ActorSqlitePublicationExpansion Open() => new(Database, App);
        internal object? Scalar(string sql) => Command(sql, command => command.ExecuteScalar());
        internal void Execute(string sql) => Command(sql, command => command.ExecuteNonQuery());

        // The runtime's publication DTOs are internal to another assembly.
        // Invoke the real acceptance boundary rather than seeding the tables.
        internal Guid Accept(params string[] subscriptions)
        {
            const BindingFlags members = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;
            var runtime = typeof(DSharp.Runtime.IActorDispatcher).Assembly;
            var requestType = runtime.GetType("DSharp.Runtime.PublicationRequest", throwOnError: true)!;
            var intentType = runtime.GetType("DSharp.Runtime.PublicationIntent", throwOnError: true)!;
            var request = Activator.CreateInstance(requestType, App, Guid.NewGuid().ToString("D"),
                new byte[] { 20, 30 }, new byte[] { 10 }, new byte[] { 40 });
            var intents = Array.CreateInstance(intentType, subscriptions.Length);
            for (var index = 0; index < subscriptions.Length; index++)
            {
                var subscription = subscriptions[index];
                intents.SetValue(Activator.CreateInstance(intentType, subscription,
                    subscription + "-public", subscription + ".pinned"), index);
            }
            var select = typeof(ActorFile).GetMethod(nameof(Select), members)!.MakeGenericMethod(intentType).Invoke(null, [intents]);
            var publication = Guid.NewGuid();
            var accepted = typeof(ActorSqlitePublicationIntake).GetMethod("Accept", members)!
                .Invoke(new ActorSqlitePublicationIntake(Database, App), [request, publication, select])!;
            Assert.Equal("Created", accepted.GetType().GetProperty("Kind")!.GetValue(accepted)!.ToString());
            return publication;
        }

        private static Func<T[]> Select<T>(T[] intents) => () => intents;

        private T Command<T>(string sql, Func<SqliteCommand, T> execute)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Database, App);
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return execute(command);
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
