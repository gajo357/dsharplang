using System.Reflection;
using DSharp.Runtime;
using DSharp.Runtime.Sqlite;
using DSharp.SpecializedExecutionFixture;
using Xunit;
using Reader = DSharp.SpecializedExecutionFixture.__DSharp_Interface_0;
using Request = DSharp.SpecializedExecutionFixture.__DSharp_Record_0;

namespace DSharp.Runtime.Sqlite.Tests.Features;

public sealed class ActorSqlitePublicationEndToEndTests
{
    private const string App = "publication-execution";
    private const string Submission = "generated-restart";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private static readonly MessageContract<Request> Message = new(SpecializedGenerated.__DSharp_Startup.Message);

    [Fact]
    public async Task GeneratedDispatchKeepsItsReceiptWhenAReopenedSubscriberFailsDuringPeerExecution()
    {
        using var file = Assert.IsAssignableFrom<IDisposable>(Activator.CreateInstance(
            typeof(ActorSqlitePublicationExecutionTests).GetNestedType("StoreFile", BindingFlags.NonPublic)!,
            nonPublic: true));
        var path = Assert.IsType<string>(Member(file, "Path"));
        string publication, firstInvocation;
        ActorSqlitePublicationSnapshot accepted;
        await using (var initial = await Start(file))
        {
            publication = await Publish(initial);
            accepted = Assert.IsType<ActorSqlitePublicationSnapshot>(
                ActorSqlitePublicationReader.ReadPublication(path, App, publication));
            Assert.Equal(Submission, accepted.SubmissionId);
            Assert.Equal("{\"amount\":9}"u8.ToArray(), accepted.Payload);
            foreach (var subscription in new[] { "audit", "billing" })
                Assert.Equal(new ActorSqliteDeliverySnapshot(publication, subscription, "target-id", "first-id"),
                    ActorSqlitePublicationReader.ReadDelivery(path, App, publication, subscription));

            var store = Assert.IsType<ActorSqliteTargetedIntake>(Member(initial, "Store"));
            Assert.Empty(store.OpenPublicationOwnership(TimeSpan.FromSeconds(30)).ReadEligibleInvocations(2));
            Assert.Empty(Reads(initial));
            firstInvocation = Assert.Single(store.ExpandPendingPublications(1)).ToString("D");
        }

        await using var owner = await Start(file, reverse: true);
        await using var peer = await Start(file, reverse: true);
        var inHandler = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var resource = Member(owner, "Provider")!;
        resource.GetType().GetProperty("Read", Instance)!.SetValue(resource, (Func<int, Task<int>>)(_ =>
        {
            inHandler.SetResult();
            return finish.Task;
        }));

        var running = Worker(owner).TryRunAsync(firstInvocation);
        ActorSqliteAttemptExit completed;
        try
        {
            await inHandler.Task.WaitAsync(Timeout);
            var recovery = Assert.IsType<ActorSqlitePublicationRecoveryPass>(
                await Worker(peer).RunRecoveryPassAsync(1, 2, 2).WaitAsync(Timeout));
            Assert.Empty(recovery.RecoveredInvocations);
            var secondInvocation = Assert.Single(recovery.Processed.ExpandedInvocations).ToString("D");
            Assert.NotEqual(firstInvocation, secondInvocation);
            var other = Assert.Single(recovery.Processed.Attempts);
            Assert.Equal(secondInvocation, other.InvocationId);
            completed = Exit(other.Result, ActorSqliteExitDisposition.Completed);
            Assert.Equal("{\"case\":\"Success\",\"value\":{\"code\":9}}"u8.ToArray(),
                Assert.IsType<byte[]>(Member(Member(completed, "Completion")!, "Payload")));
            Assert.False(running.IsCompleted);
        }
        finally
        {
            finish.TrySetException(new IOException("subscriber failed after its peer completed"));
        }

        var failed = Exit(await running.WaitAsync(Timeout), ActorSqliteExitDisposition.Failed);
        Assert.NotNull(Member(failed, "Fault"));
        Assert.Equal(firstInvocation, failed.Work.InvocationId);
        Assert.Equal(new[] { "audit", "billing" },
            new[] { failed.Work.SubscriptionId, completed.Work.SubscriptionId }.Order(StringComparer.Ordinal));
        Assert.All(new[] { failed, completed }, exit =>
        {
            Assert.Equal(publication, exit.Work.PublicationId);
            Assert.Equal("target-id", exit.Work.RequestedActorId);
            Assert.Equal("first-id", exit.Work.SelectedActorId);
            Assert.Null(exit.Work.ParentInvocationId);
            Assert.Null(exit.Work.ParentAttemptId);
        });

        Assert.Equal(publication, await Publish(peer));
        var retained = Assert.IsType<ActorSqlitePublicationSnapshot>(
            ActorSqlitePublicationReader.ReadPublication(path, App, publication));
        Assert.Equal(accepted.SubmissionId, retained.SubmissionId);
        Assert.Equal(accepted.Contract, retained.Contract);
        Assert.Equal(accepted.Payload, retained.Payload);
        var idle = Assert.IsType<ActorSqlitePublicationRecoveryPass>(await Worker(peer).RunRecoveryPassAsync(2, 2, 2));
        Assert.Empty(idle.RecoveredInvocations);
        Assert.Empty(idle.Processed.ExpandedInvocations);
        Assert.Empty(idle.Processed.Attempts);
        Assert.Equal(0, Member(Member(owner, "Provider")!, "PredicateVisits"));
        Assert.Equal(0, Member(Member(peer, "Provider")!, "PredicateVisits"));
        Assert.Equal([9], Reads(owner));
        Assert.Equal([9], Reads(peer));
    }

    private static ActorSqliteAttemptExit Exit(ActorSqliteExecutionResult result, ActorSqliteExitDisposition disposition)
    {
        Assert.Equal(ActorSqliteExecutionStatus.Exited, result.Status);
        var exit = Assert.IsType<ActorSqliteAttemptExit>(result.Exit);
        Assert.Equal(disposition, exit.Disposition);
        return exit;
    }

    // Reuse the pinned generated subscriber setup through the existing SQLite test boundary.
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static async Task<IAsyncDisposable> Start(IDisposable file, bool reverse = false)
    {
        var start = typeof(ActorSqlitePublicationExecutionTests).GetMethod("Start", BindingFlags.Static | BindingFlags.NonPublic)!;
        var pending = Assert.IsAssignableFrom<Task>(start.Invoke(null, [file, reverse, false, "request-v1"]));
        await pending;
        return Assert.IsAssignableFrom<IAsyncDisposable>(Member(pending, "Result"));
    }

    private static object? Member(object owner, string name) =>
        owner.GetType().GetProperty(name, Instance)?.GetValue(owner) ?? owner.GetType().GetField(name, Instance)?.GetValue(owner);

    private static List<int> Reads(IAsyncDisposable host) => Assert.IsType<List<int>>(Member(Member(host, "Provider")!, "Reads"));

    private static ActorSqlitePublicationExecutor<Reader> Worker(IAsyncDisposable host) =>
        Assert.IsType<ActorSqlitePublicationExecutor<Reader>>(Member(host, "Worker"));

    private static async Task<string> Publish(IAsyncDisposable host)
    {
        var router = Member(host, "Router")!;
        var dispatcher = Assert.IsAssignableFrom<IActorDispatcher>(router.GetType()
            .GetMethod("ForPublicationSubmission", Instance)!.MakeGenericMethod(typeof(Request))
            .Invoke(router, [Submission, Message, Member(host, "Input")]));
        var receipt = await GeneratedPublicationEntry.publish(dispatcher, new Request(9));
        return Assert.IsType<Guid>(Member(receipt, "PublicationId")).ToString("D");
    }
}
