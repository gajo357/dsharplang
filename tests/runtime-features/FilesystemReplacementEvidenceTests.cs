using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class FilesystemReplacementEvidenceTests
{
    [Fact]
    public async Task CancelledDirectOverwriteLeavesTheWrittenPrefix()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-direct-write-");
        try
        {
            var destination = Path.Combine(directory.FullName, "document");
            var prefix = "new prefix"u8.ToArray();
            var remainder = " and remainder"u8.ToArray();
            await File.WriteAllBytesAsync(destination, "original complete document"u8.ToArray());

            using var cancellation = new CancellationTokenSource();
            await using (var writer = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await writer.WriteAsync(prefix);
                await writer.FlushAsync();
                cancellation.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                    await writer.WriteAsync(remainder, cancellation.Token));
            }

            Assert.Equal(prefix, await File.ReadAllBytesAsync(destination));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task CancellationBeforeReplacementPreservesTheFileAndAllowsAnIdenticalRetry()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-file-replacement-");
        try
        {
            var destination = Path.Combine(directory.FullName, "document");
            var stage = Path.Combine(directory.FullName, "document.stage");
            var original = "original complete document"u8.ToArray();
            var replacement = "replacement document"u8.ToArray();
            await File.WriteAllBytesAsync(destination, original);

            using var cancellation = new CancellationTokenSource();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => StageAndReplaceAsync(
                destination, stage, replacement, () =>
                {
                    Assert.Equal(original, File.ReadAllBytes(destination));
                    Assert.Equal(replacement, File.ReadAllBytes(stage));
                    cancellation.Cancel();
                }, cancellation.Token));
            Assert.Equal(original, await File.ReadAllBytesAsync(destination));
            Assert.False(File.Exists(stage));

            await StageAndReplaceAsync(destination, stage, replacement,
                () => Assert.Equal(original, File.ReadAllBytes(destination)));
            Assert.Equal(replacement, await File.ReadAllBytesAsync(destination));
            Assert.False(File.Exists(stage));

            await StageAndReplaceAsync(destination, stage, replacement,
                () => Assert.Equal(replacement, File.ReadAllBytes(destination)));
            Assert.Equal(replacement, await File.ReadAllBytesAsync(destination));
            Assert.Equal(destination, Assert.Single(Directory.EnumerateFileSystemEntries(directory.FullName)));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task StageAndReplaceAsync(string destination, string stage, byte[] replacement,
        Action beforeMove, CancellationToken cancellationToken = default)
    {
        var stagedStream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            await using (stagedStream)
            {
                await stagedStream.WriteAsync(replacement, cancellationToken);
                await stagedStream.FlushAsync(cancellationToken);
            }

            beforeMove();
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(stage, destination, overwrite: true);
        }
        finally
        {
            File.Delete(stage);
        }
    }
}
