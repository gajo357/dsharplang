using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class FilesystemStagePublicationFailureTests
{
    [Fact]
    public async Task NoOverwriteConflictKeepsThePublishedWinnerAndRemovesTheLosingStage()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-stage-publish-conflict-");
        try
        {
            var destination = Path.Combine(directory.FullName, "document");
            var losingStage = Path.Combine(directory.FullName, "document.first-stage");
            var winningStage = Path.Combine(directory.FullName, "document.second-stage");
            var loser = "prepared first"u8.ToArray();
            var winner = "published first"u8.ToArray();
            var winnerPublished = false;

            await Assert.ThrowsAnyAsync<IOException>(() => PublishStageAsync(
                destination, losingStage, loser, overwrite: false, prepared: async () =>
                {
                    Assert.Equal(loser, await File.ReadAllBytesAsync(losingStage));
                    Assert.False(File.Exists(destination));
                    await PublishStageAsync(destination, winningStage, winner, overwrite: false,
                        prepared: () => Task.CompletedTask);
                    winnerPublished = true;
                }));

            Assert.True(winnerPublished);
            Assert.Equal(winner, await File.ReadAllBytesAsync(destination));
            Assert.Equal(destination, Assert.Single(Directory.EnumerateFileSystemEntries(directory.FullName)));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task FailedMoveLeavesTheDestinationDirectoryIntactAndAllowsACorrectedRetry()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-stage-publish-directory-");
        try
        {
            var destination = Path.Combine(directory.FullName, "document");
            var stage = Path.Combine(directory.FullName, "document.stage");
            var child = Path.Combine(destination, "owned-child");
            var original = "contents of existing child"u8.ToArray();
            var replacement = "complete replacement document"u8.ToArray();
            var prepared = false;
            Directory.CreateDirectory(destination);
            await File.WriteAllBytesAsync(child, original);

            var failure = await Record.ExceptionAsync(() => PublishStageAsync(
                destination, stage, replacement, overwrite: true, prepared: async () =>
                {
                    Assert.Equal(replacement, await File.ReadAllBytesAsync(stage));
                    Assert.Equal(original, await File.ReadAllBytesAsync(child));
                    prepared = true;
                }));

            Assert.True(prepared);
            Assert.True(failure is IOException or UnauthorizedAccessException, failure?.ToString());
            Assert.True(Directory.Exists(destination));
            Assert.Equal(original, await File.ReadAllBytesAsync(child));
            Assert.Equal(destination, Assert.Single(Directory.EnumerateFileSystemEntries(directory.FullName)));

            File.Delete(child);
            Directory.Delete(destination);
            var corrected = "writable destination file"u8.ToArray();
            await File.WriteAllBytesAsync(destination, corrected);

            await PublishStageAsync(destination, stage, replacement, overwrite: true, prepared: async () =>
            {
                Assert.Equal(corrected, await File.ReadAllBytesAsync(destination));
                Assert.Equal(replacement, await File.ReadAllBytesAsync(stage));
            });
            Assert.Equal(replacement, await File.ReadAllBytesAsync(destination));
            Assert.Equal(destination, Assert.Single(Directory.EnumerateFileSystemEntries(directory.FullName)));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task PublishStageAsync(string destination, string stage, byte[] contents,
        bool overwrite, Func<Task> prepared)
    {
        var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var published = false;
        try
        {
            await using (stream)
            {
                await stream.WriteAsync(contents);
                await stream.FlushAsync();
            }

            await prepared();
            File.Move(stage, destination, overwrite);
            published = true;
        }
        finally
        {
            if (!published) File.Delete(stage);
        }
    }
}
