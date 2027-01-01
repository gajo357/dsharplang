using System.Reflection;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using Xunit;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqlitePublicationRecoveryTests
{
    private const string App = "publication-recovery";
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);
    private static readonly Guid First = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid Second = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid Empty = Guid.Parse("10000000-0000-0000-0000-000000000003");

    [Fact]
    public void ReopeningTheBoundStoreRecoversOnlyPendingPairsAcrossPublications()
    {
        using var file = new BoundFile();
        file.Accept(Second, "audit");
        file.Accept(First, "send", "audit");
        file.Accept(Empty);
        var existing = Assert.IsType<Guid>(file.Expansion().Expand(First, "audit"));
        var store = file.Open();

        var first = Assert.Single(store.ExpandPendingPublications(1));
        AssertPinned(Work(file, first), First, "send");
        Assert.Equal(2L, file.Count("actor_invocations"));

        var second = Assert.Single(file.Open().ExpandPendingPublications(10));
        AssertPinned(Work(file, second), Second, "audit");
        AssertPinned(Work(file, existing), First, "audit");
        Assert.Empty(file.Open().ExpandPendingPublications(10));
        Assert.Equal(3L, file.Count("actor_invocations"));
        Assert.Equal(3L, file.Count("actor_invocation_lifecycle"));
        Assert.Equal(0L, file.Count("actor_attempts"));
        Assert.Null(store.OpenOwnership(TimeSpan.FromSeconds(10)).Claim(first.ToString("D")));
    }

    [Fact]
    public async Task CompetingPassesHaveOneLogicalInvocationPerFrozenPair()
    {
        using var file = new BoundFile();
        file.Accept(First, "audit", "send");
        using var start = new Barrier(2);
        Task<IReadOnlyList<Guid>> Recover() => Task.Run(() =>
        {
            var store = file.Open();
            Assert.True(start.SignalAndWait(Deadline));
            return store.ExpandPendingPublications(2);
        });

        var batches = await Task.WhenAll(Recover(), Recover()).WaitAsync(Deadline);
        var work = batches.SelectMany(batch => batch).Distinct().Select(id => Work(file, id))
            .OrderBy(record => record.SubscriptionId, StringComparer.Ordinal).ToArray();
        Assert.Equal(2, work.Length);
        AssertPinned(work[0], First, "audit");
        AssertPinned(work[1], First, "send");
        Assert.Equal(2L, file.Count("actor_invocations"));
        Assert.Equal(2L, file.Count("actor_invocation_lifecycle"));
        Assert.Equal(0L, file.Count("actor_attempts"));
    }

    [Fact]
    public void CancellationAfterTheFirstCommitLeavesOnlyUnfinishedWorkToRecover()
    {
        using var file = new BoundFile();
        file.Accept(First, "audit");
        file.Accept(Second, "send");
        using var cancel = new CancellationTokenSource();

        Assert.Throws<OperationCanceledException>(() => file.Expansion(afterCommit: cancel.Cancel)
            .ExpandPending(10, cancel.Token));
        Assert.Equal(1L, file.Count("actor_invocations"));
        Assert.Empty(file.Expansion().ReadPending(First, 10));
        Assert.Equal(new[] { "send" }, file.Expansion().ReadPending(Second, 10));

        var remaining = Assert.Single(file.Open().ExpandPendingPublications(10));
        AssertPinned(Work(file, remaining), Second, "send");
        Assert.Equal(2L, file.Count("actor_invocations"));
        Assert.Equal(0L, file.Count("actor_attempts"));

        var missing = new ActorSqliteTargetedIntake(file.Database + ".missing", App, TimeSpan.FromDays(1));
        Assert.Throws<OperationCanceledException>(() => missing.ExpandPendingPublications(1, cancel.Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => missing.ExpandPendingPublications(0));
        Assert.False(File.Exists(file.Database + ".missing"));
    }

    private static ActorSqlitePinnedWork Work(BoundFile file, Guid invocation) =>
        Assert.IsType<ActorSqlitePinnedWork>(ActorSqlitePinnedWorkReader.Read(file.Database, App, invocation.ToString("D")));

    private static void AssertPinned(ActorSqlitePinnedWork work, Guid publication, string subscription)
    {
        Assert.Equal(publication.ToString("D"), work.PublicationId);
        Assert.Equal(subscription, work.SubscriptionId);
        Assert.Equal(subscription + "-target", work.RequestedActorId);
        Assert.Equal(subscription + "-pinned", work.SelectedActorId);
        Assert.Equal(new byte[] { 1, 2 }, work.Contract);
        Assert.Equal(new byte[] { 3, 4 }, work.Payload);
        Assert.Equal("dispatch", work.Operation);
        Assert.Null(work.ParentInvocationId);
        Assert.Null(work.ParentAttemptId);
    }

    private sealed class BoundFile : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dsharp-publication-recovery-");
        internal string Database => Path.Combine(directory.FullName, "actors.db");

        internal BoundFile() => ActorSqliteDatabase.OpenAndBind(Database, App).Dispose();

        internal ActorSqliteTargetedIntake Open() => new(Database, App, TimeSpan.FromDays(1));
        internal ActorSqlitePublicationExpansion Expansion(Action? afterCommit = null) =>
            new(Database, App, afterCommit: afterCommit);

        internal void Accept(Guid publication, params string[] subscriptions)
        {
            // The core DTOs are internal to their assembly. Use the real
            // admission transaction rather than filling SQLite tables directly.
            var runtime = typeof(IActorDispatcher).Assembly;
            var requestType = runtime.GetType("DSharp.Runtime.PublicationRequest", throwOnError: true)!;
            var intentType = runtime.GetType("DSharp.Runtime.PublicationIntent", throwOnError: true)!;
            var request = Activator.CreateInstance(requestType, App, publication.ToString("D"),
                new byte[] { 3, 4 }, new byte[] { 1, 2 }, Array.Empty<byte>());
            var intents = Array.CreateInstance(intentType, subscriptions.Length);
            for (var index = 0; index < subscriptions.Length; index++)
            {
                var subscription = subscriptions[index];
                intents.SetValue(Activator.CreateInstance(intentType, subscription, subscription + "-target",
                    subscription + "-pinned"), index);
            }
            var selector = typeof(BoundFile).GetMethod(nameof(FrozenIntents), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(intentType).Invoke(null, [intents]);
            var intake = new ActorSqlitePublicationIntake(Database, App);
            var result = typeof(ActorSqlitePublicationIntake).GetMethod("Accept", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(intake, [request, publication, selector]);
            Assert.Equal("Created", result?.GetType().GetProperty("Kind")?.GetValue(result)?.ToString());
        }

        private static Func<T[]> FrozenIntents<T>(T[] items) => () => items;

        internal long Count(string table)
        {
            using var connection = ActorSqliteDatabase.OpenBound(Database, App);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM " + table;
            return Assert.IsType<long>(command.ExecuteScalar());
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
