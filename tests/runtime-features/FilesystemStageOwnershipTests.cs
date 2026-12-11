using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class FilesystemStageOwnershipTests
{
    [Fact]
    public async Task CancellingOnePreparedReplacementLeavesTheOtherStageIntact()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-overlapping-file-stages-");
        try
        {
            var destination = Path.Combine(directory.FullName, "document");
            var keptStage = Path.Combine(directory.FullName, "document.keep");
            var cancelledStage = Path.Combine(directory.FullName, "document.cancel");
            var original = "original contents"u8.ToArray();
            var kept = "first prepared replacement"u8.ToArray();
            var cancelled = "second prepared replacement"u8.ToArray();
            await File.WriteAllBytesAsync(destination, original);

            using var cancellation = new CancellationTokenSource();
            await StageAndReplaceAsync(destination, keptStage, kept, async () =>
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => StageAndReplaceAsync(
                    destination, cancelledStage, cancelled, async () =>
                    {
                        Assert.Equal(original, await File.ReadAllBytesAsync(destination));
                        Assert.Equal(kept, await File.ReadAllBytesAsync(keptStage));
                        Assert.Equal(cancelled, await File.ReadAllBytesAsync(cancelledStage));
                        cancellation.Cancel();
                    }, cancellation.Token));

                Assert.False(File.Exists(cancelledStage));
                Assert.Equal(original, await File.ReadAllBytesAsync(destination));
                Assert.Equal(kept, await File.ReadAllBytesAsync(keptStage));
            });

            Assert.Equal(kept, await File.ReadAllBytesAsync(destination));
            Assert.Equal(destination, Assert.Single(Directory.EnumerateFileSystemEntries(directory.FullName)));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task FailedExclusiveStageAcquisitionLeavesTheOwnersBytesIntact()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-file-stage-collision-");
        try
        {
            var destination = Path.Combine(directory.FullName, "document");
            var stage = Path.Combine(directory.FullName, "document.stage");
            var original = "original contents"u8.ToArray();
            var owner = "owner replacement"u8.ToArray();
            var contender = "contending replacement"u8.ToArray();
            await File.WriteAllBytesAsync(destination, original);

            await StageAndReplaceAsync(destination, stage, owner, async () =>
            {
                var contenderPrepared = false;
                await Assert.ThrowsAnyAsync<IOException>(() => StageAndReplaceAsync(
                    destination, stage, contender, () =>
                    {
                        contenderPrepared = true;
                        return Task.CompletedTask;
                    }));

                Assert.False(contenderPrepared);
                Assert.Equal(original, await File.ReadAllBytesAsync(destination));
                Assert.Equal(owner, await File.ReadAllBytesAsync(stage));
            });

            Assert.Equal(owner, await File.ReadAllBytesAsync(destination));
            Assert.Equal(destination, Assert.Single(Directory.EnumerateFileSystemEntries(directory.FullName)));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task StageAndReplaceAsync(string destination, string stage, byte[] contents,
        Func<Task> prepared, CancellationToken cancellationToken = default)
    {
        // Only the operation that acquires the stage may clean it up.
        var writer = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var published = false;
        try
        {
            await using (writer)
            {
                await writer.WriteAsync(contents, cancellationToken);
                await writer.FlushAsync(cancellationToken);
            }

            await prepared();
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(stage, destination, overwrite: true);
            published = true;
        }
        finally
        {
            if (!published) File.Delete(stage);
        }
    }
}
