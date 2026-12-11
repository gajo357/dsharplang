using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class FilesystemAttemptRetryTests
{
    private sealed record Writer(StagedWrite Stage);

    [Fact]
    public async Task RetryingTheSameInvocationReplaysReplacementWithTheSameBytes()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-filesystem-attempt-retry-");
        try
        {
            const string application = "files";
            const string submission = "replacement";
            const string implementation = "writer";
            var destination = Path.Combine(directory.FullName, "document");
            var payload = "complete replacement"u8.ToArray();
            await File.WriteAllBytesAsync(destination, "before replacement"u8.ToArray());

            var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
            store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
            var invocation = Guid.NewGuid();
            var firstAttempt = Guid.NewGuid();
            var firstToken = Guid.NewGuid();
            var retryAttempt = Guid.NewGuid();
            var retryToken = Guid.NewGuid();
            var publications = new List<Guid>();
            var injectedFault = new IOException("Injected fault after replacing the destination.");

            var request = new TargetedRequest(application, submission, TargetedOperation.Dispatch,
                "replace", payload, [1], []);
            Assert.Equal(TargetedAcceptKind.Created, store.Accept(request, invocation, implementation).Kind);

            Task<AttemptObservation<int>> Run(Guid attempt, Guid token, bool failAfterPublication)
            {
                var claim = new ClaimedAttempt(store.Claim(application, submission, invocation, attempt, token,
                    TimeSpan.FromSeconds(30)));
                StagedWrite? stagedWrite = null;
                return claim.ObserveOwnedWithContext<Writer, byte[], int>(implementation,
                    record => record.Request.Payload,
                    async (context, scope, ct) =>
                    {
                        Assert.Equal(invocation, context.InvocationId);
                        Assert.Equal(attempt, context.AttemptId);
                        var stagePath = Path.Combine(directory.FullName, $"{context.AttemptId:N}.stage");
                        stagedWrite = await scope.AcquireAsync(
                            _ => ValueTask.FromResult(new StagedWrite(stagePath, destination)),
                            stage => stage.DisposeAsync(), ct);
                    },
                    (_, _) => new Writer(Assert.IsType<StagedWrite>(stagedWrite)),
                    async (writer, bytes, ct) =>
                    {
                        await writer.Stage.PublishAsync(bytes, ct);
                        publications.Add(attempt);
                        if (failAfterPublication) throw injectedFault;
                        return bytes.Length;
                    });
            }

            var first = await Run(firstAttempt, firstToken, failAfterPublication: true);
            Assert.False(first.HasResult);
            Assert.Same(injectedFault, first.HandleException);
            Assert.Null(first.SetupException);
            Assert.Null(first.CleanupException);
            Assert.Equal(firstAttempt, Assert.Single(publications));
            Assert.Equal(payload, await File.ReadAllBytesAsync(destination));
            Assert.Equal(destination, Assert.Single(Directory.EnumerateFileSystemEntries(directory.FullName)));

            var running = Assert.IsType<TargetedOwnership>(store.GetOwnership(application, submission, invocation));
            Assert.Equal(TargetedAttemptState.Running, running.State);
            Assert.Null(running.Completion);
            var rescheduled = store.RescheduleAfterFault(application, submission, invocation, firstAttempt, firstToken,
                TimeSpan.Zero, new TargetedFault([1], [1]));
            Assert.Equal(AttemptTransitionStatus.Applied, rescheduled.Status);
            var eligible = Assert.IsType<TargetedOwnership>(rescheduled.Ownership);
            Assert.Equal(TargetedAttemptState.Eligible, eligible.State);
            Assert.Equal(firstAttempt, Assert.Single(eligible.History).AttemptId);

            var retry = await Run(retryAttempt, retryToken, failAfterPublication: false);
            Assert.True(retry.HasResult);
            Assert.Equal(payload.Length, retry.Result);
            Assert.Null(retry.SetupException);
            Assert.Null(retry.HandleException);
            Assert.Null(retry.CleanupException);
            Assert.Equal([firstAttempt, retryAttempt], publications);
            Assert.Equal(payload, await File.ReadAllBytesAsync(destination));
            Assert.Equal(destination, Assert.Single(Directory.EnumerateFileSystemEntries(directory.FullName)));

            byte[] count = [checked((byte)retry.Result)];
            var completion = new TargetedCompletion(count, [1]);
            Assert.Equal(AttemptTransitionStatus.InvalidOwner,
                store.Complete(application, submission, invocation, firstAttempt, firstToken, completion).Status);
            var completed = store.Complete(application, submission, invocation, retryAttempt, retryToken, completion);
            Assert.Equal(AttemptTransitionStatus.Applied, completed.Status);
            var result = Assert.IsType<TargetedOwnership>(completed.Ownership);
            Assert.Equal(TargetedAttemptState.Completed, result.State);
            Assert.Equal(invocation, result.Invocation.InvocationId);
            Assert.Equal(retryAttempt, result.AttemptId);
            Assert.Equal(count, Assert.IsType<TargetedCompletion>(result.Completion).Payload);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed class StagedWrite(string stagePath, string destination) : IAsyncDisposable
    {
        private readonly FileStream stream = new(stagePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        private bool published;

        internal async Task PublishAsync(byte[] bytes, CancellationToken token)
        {
            await stream.WriteAsync(bytes, token);
            await stream.DisposeAsync();
            File.Move(stagePath, destination, overwrite: true);
            published = true;
        }

        public async ValueTask DisposeAsync()
        {
            try { await stream.DisposeAsync(); }
            finally { if (!published) File.Delete(stagePath); }
        }
    }
}
