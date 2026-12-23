using System.Collections.Immutable;
using System.Runtime.InteropServices;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfinedFilesystemWriterTests
{
    [Fact]
    public Task WritesIndependentBoundedFiles() => WithRootAsync(async (root, writer) =>
    {
        var counts = await Task.WhenAll(
            writer.WriteNewAsync("première.txt", Chunks([1, 2], [3, 4])),
            writer.WriteNewAsync("second.txt", Chunks([5], [6, 7])));

        Assert.Equal(new[] { 4, 3 }, counts);
        await AssertReleasedContentsAsync(root, "première.txt", [1, 2, 3, 4]);
        await AssertReleasedContentsAsync(root, "second.txt", [5, 6, 7]);
        Assert.Equal(2, Directory.GetFileSystemEntries(root).Length);
    });

    [Fact]
    public Task DeniesExistingFilesAndInvalidNamesAndPreCanceledCreation() => WithRootAsync(async (root, writer) =>
    {
        var existing = Path.Combine(root, "existing.txt");
        await File.WriteAllBytesAsync(existing, [8]);
        await Assert.ThrowsAsync<IOException>(() => writer.WriteNewAsync("existing.txt", Chunks([1])));
        await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteNewAsync("nested/file.txt", Chunks([1])));
        await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteNewAsync(existing, Chunks([1])));
        await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteNewAsync(".DSHARP-REPLACEMENT-reserved", Chunks([1])));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            writer.WriteNewAsync("canceled.txt", Chunks([1]), cancellation.Token));

        await AssertReleasedContentsAsync(root, "existing.txt", [8]);
        Assert.Equal(existing, Assert.Single(Directory.GetFileSystemEntries(root)));
    });

    [Fact]
    public Task FailureAndByteLimitLeaveOnlyCompletedChunks() => WithRootAsync(async (root, writer) =>
    {
        var fault = await Assert.ThrowsAsync<IOException>(() => writer.WriteNewAsync("faulted.txt", FaultAfterPrefix()));
        Assert.Equal("The filesystem capability could not write the file.", fault.Message);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            writer.WriteNewAsync("limited.txt", Chunks([3, 4], [5, 6, 7])));

        await AssertReleasedContentsAsync(root, "faulted.txt", [1, 2]);
        await AssertReleasedContentsAsync(root, "limited.txt", [3, 4]);
        Assert.Equal(1, await writer.WriteNewAsync("independent.txt", Chunks([9])));
        await AssertReleasedContentsAsync(root, "independent.txt", [9]);
    });

    [Fact]
    public Task CancellationAfterACompletedChunkPreservesItAndReleasesTheFile() => WithRootAsync(async (root, writer) =>
    {
        using var cancellation = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            writer.WriteNewAsync("canceled.txt", CancelAfterPrefix(cancellation), cancellation.Token));

        await AssertReleasedContentsAsync(root, "canceled.txt", [1, 2]);
        Assert.Equal(2, await writer.WriteNewAsync("independent.txt", Chunks([6, 7])));
        await AssertReleasedContentsAsync(root, "independent.txt", [6, 7]);
    });

    private static async IAsyncEnumerable<ImmutableArray<byte>> Chunks(params ImmutableArray<byte>[] chunks)
    {
        foreach (var chunk in chunks)
        {
            await Task.Yield();
            yield return chunk;
        }
    }

    private static async IAsyncEnumerable<ImmutableArray<byte>> FaultAfterPrefix()
    {
        yield return [1, 2];
        await Task.Yield();
        throw new IOException("Controlled failure from the local input.");
    }

    private static async IAsyncEnumerable<ImmutableArray<byte>> CancelAfterPrefix(CancellationTokenSource cancellation)
    {
        yield return [1, 2];
        await Task.Yield();
        cancellation.Cancel();
        yield return [3, 4];
    }

    private static async Task AssertReleasedContentsAsync(string root, string name, byte[] expected)
    {
        var path = Path.Combine(root, name);
        Assert.DoesNotContain(OpenFileTargets(), target => target == path);
        using var proof = File.OpenRead(path);
        Assert.Contains(path, OpenFileTargets());
        using var received = new MemoryStream();
        await proof.CopyToAsync(received);
        Assert.Equal(expected, received.ToArray());
    }

    private static IEnumerable<string?> OpenFileTargets() => Directory.EnumerateFileSystemEntries("/proc/self/fd")
        .Select(path => new FileInfo(path).LinkTarget);

    private static async Task WithRootAsync(Func<string, ConfinedFilesystemWriter, Task> test)
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            Assert.Throws<PlatformNotSupportedException>(() => new ConfinedFilesystemWriter(Path.GetTempPath(), 4));
            return;
        }

        var fixture = Directory.CreateTempSubdirectory("dsharp-confined-write-").FullName;
        try
        {
            using var writer = new ConfinedFilesystemWriter(fixture, 4);
            await test(fixture, writer);
        }
        finally
        {
            Directory.Delete(fixture, recursive: true);
        }
        Assert.False(Directory.Exists(fixture));
    }
}
