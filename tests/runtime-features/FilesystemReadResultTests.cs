using System.Collections.Immutable;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class FilesystemReadResultTests
{
    private const int PrefixLength = 4;

    [Fact]
    public async Task CompletedReadKeepsItsBytesAfterTheFileAndScratchBufferAreReused()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-file-read-result-");
        try
        {
            var path = Path.Combine(directory.FullName, "document");
            var original = "old: payload"u8.ToArray();
            var updated = "new: payload"u8.ToArray();
            var scratch = new byte[original.Length];
            await File.WriteAllBytesAsync(path, original);

            var first = await ReadFixtureSnapshotAsync(path, scratch);
            Assert.Equal(original, first.ToArray());

            await using (var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                await writer.WriteAsync(updated);
            var second = await ReadFixtureSnapshotAsync(path, scratch);

            Assert.Equal(updated, scratch);
            Assert.Equal(updated, second.ToArray());
            Assert.Equal(original, first.ToArray());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task TruncatedReadReturnsNoPartialValueAndReleasesTheFileForRetry()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-file-short-read-");
        try
        {
            var path = Path.Combine(directory.FullName, "document");
            var original = "old: complete contents"u8.ToArray();
            var scratch = new byte[original.Length];
            const byte unread = 0xCC;
            Array.Fill(scratch, unread);
            await File.WriteAllBytesAsync(path, original);

            ImmutableArray<byte> result = default;
            await Assert.ThrowsAsync<EndOfStreamException>(async () =>
            {
                result = await ReadFixtureSnapshotAsync(path, scratch, async () =>
                {
                    Assert.Equal(original[..PrefixLength], scratch[..PrefixLength]);
                    await using var truncatingWriter = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                    truncatingWriter.SetLength(PrefixLength);
                    await truncatingWriter.FlushAsync();
                });
            });

            Assert.True(result.IsDefault);
            Assert.Equal(PrefixLength, new FileInfo(path).Length);
            Assert.All(scratch[PrefixLength..], value => Assert.Equal(unread, value));

            await using (var repairWriter = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None))
                await repairWriter.WriteAsync(original);
            var retry = await ReadFixtureSnapshotAsync(path, scratch);
            Assert.Equal(original, retry.ToArray());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task<ImmutableArray<byte>> ReadFixtureSnapshotAsync(
        string path, byte[] scratch, Func<Task>? afterPrefix = null)
    {
        // Require an actual second read after the test changes the file.
        await using var reader = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite, bufferSize: 1, useAsync: true);
        await reader.ReadExactlyAsync(scratch.AsMemory(0, PrefixLength));
        if (afterPrefix is not null) await afterPrefix();
        await reader.ReadExactlyAsync(scratch.AsMemory(PrefixLength));

        return ImmutableArray.CreateRange(scratch);
    }
}
