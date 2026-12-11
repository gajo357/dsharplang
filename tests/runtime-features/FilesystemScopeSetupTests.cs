using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class FilesystemScopeSetupTests
{
    private static readonly TimeSpan TestDeadline = TimeSpan.FromSeconds(10);
    private sealed record Readers(FileStream First, FileStream Second);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InterruptedSecondAcquisitionReleasesOnlyTheFirstOwnedReader(bool cancel)
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-filesystem-setup-");
        try
        {
            var firstPath = Path.Combine(directory.FullName, "first");
            var secondPath = Path.Combine(directory.FullName, "second");
            await File.WriteAllBytesAsync(firstPath, [7]);
            await File.WriteAllBytesAsync(secondPath, [11]);

            var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
            store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
            var releases = new List<string>();
            var actorCalls = 0;
            var handleCalls = 0;
            using var cancellation = new CancellationTokenSource();
            var secondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            IOException? sharingException = null;

            async ValueTask DisposeReaderAsync(FileStream stream)
            {
                var name = Path.GetFileName(stream.Name);
                await stream.DisposeAsync();
                releases.Add(name);
            }

            Task<AttemptObservation<(int First, int Second)>> Start(
                string key, Func<CancellationToken, ValueTask<FileStream>> acquireSecond, CancellationToken token = default)
            {
                var id = Guid.NewGuid();
                var request = new TargetedRequest("files", key, TargetedOperation.Dispatch, "reader", [1], [1], []);
                Assert.Equal(TargetedAcceptKind.Created, store.Accept(request, id, "worker").Kind);
                var claim = new ClaimedAttempt(store.Claim(
                    "files", key, id, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromSeconds(30)));
                FileStream? first = null;
                FileStream? second = null;

                return claim.ObserveOwned<Readers, byte, (int First, int Second)>("worker",
                    record => Assert.Single(record.Request.Payload),
                    async (scope, ct) =>
                    {
                        first = await scope.AcquireAsync(_ => ValueTask.FromResult(OpenExclusive(firstPath)), DisposeReaderAsync, ct);
                        second = await scope.AcquireAsync(acquireSecond, DisposeReaderAsync, ct);
                    },
                    _ =>
                    {
                        actorCalls++;
                        return new Readers(Assert.IsType<FileStream>(first), Assert.IsType<FileStream>(second));
                    },
                    (readers, _, _) =>
                    {
                        handleCalls++;
                        return Task.FromResult((readers.First.ReadByte(), readers.Second.ReadByte()));
                    },
                    token);
            }

            async ValueTask<FileStream> InterruptSecondAsync(CancellationToken token)
            {
                Assert.ThrowsAny<IOException>(() => { using var contender = OpenExclusive(firstPath); });
                if (cancel)
                {
                    secondEntered.SetResult();
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }

                try { return OpenExclusive(secondPath); }
                catch (IOException error)
                {
                    sharingException = error;
                    throw;
                }
            }

            await using (var blocker = OpenExclusive(secondPath))
            {
                var pending = Start("interrupted", InterruptSecondAsync, cancellation.Token);
                AttemptObservation<(int First, int Second)> failed;
                try
                {
                    if (cancel)
                    {
                        await secondEntered.Task.WaitAsync(TestDeadline);
                        Assert.False(pending.IsCompleted);
                        Assert.ThrowsAny<IOException>(() => { using var contender = OpenExclusive(firstPath); });
                    }
                }
                finally
                {
                    if (cancel) cancellation.Cancel();
                    failed = await pending.WaitAsync(TestDeadline);
                }

                Assert.False(failed.HasResult);
                Assert.Null(failed.HandleException);
                Assert.Null(failed.CleanupException);
                if (cancel)
                {
                    var error = Assert.IsAssignableFrom<OperationCanceledException>(failed.SetupException);
                    Assert.Equal(cancellation.Token, error.CancellationToken);
                    Assert.Null(sharingException);
                }
                else
                {
                    Assert.Same(sharingException, Assert.IsAssignableFrom<IOException>(failed.SetupException));
                }

                Assert.Equal(0, actorCalls);
                Assert.Equal(0, handleCalls);
                Assert.Equal(["first"], releases);
                await using var releasedFirst = OpenExclusive(firstPath);
                Assert.Equal(7, releasedFirst.ReadByte());
                Assert.Equal(11, blocker.ReadByte());
                Assert.ThrowsAny<IOException>(() => { using var contender = OpenExclusive(secondPath); });
            }

            releases.Clear();
            var fresh = await Start("fresh", _ => ValueTask.FromResult(OpenExclusive(secondPath))).WaitAsync(TestDeadline);
            Assert.True(fresh.HasResult);
            Assert.Equal((7, 11), fresh.Result);
            Assert.Null(fresh.SetupException);
            Assert.Null(fresh.HandleException);
            Assert.Null(fresh.CleanupException);
            Assert.Equal(1, actorCalls);
            Assert.Equal(1, handleCalls);
            Assert.Equal(["second", "first"], releases);
            await using var firstProbe = OpenExclusive(firstPath);
            await using var secondProbe = OpenExclusive(secondPath);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static FileStream OpenExclusive(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.None);
}
