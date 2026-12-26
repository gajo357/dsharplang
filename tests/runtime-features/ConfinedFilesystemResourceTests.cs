using System.Collections.Immutable;
using System.Runtime.InteropServices;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfinedFilesystemResourceTests
{
    private const ConfinedFilesystemOperations Operations =
        ConfinedFilesystemOperations.Read | ConfinedFilesystemOperations.Create | ConfinedFilesystemOperations.Replace;

    [Fact]
    public Task OneLimitAppliesToAllEnabledOperations() => WithResourceAsync(async (root, resource) =>
    {
        var oversized = Path.Combine(root, "oversized.txt");
        var destination = Path.Combine(root, "destination.txt");
        await File.WriteAllBytesAsync(oversized, [1, 2, 3, 4]);
        await File.WriteAllBytesAsync(destination, [5]);

        var refused = await Assert.ThrowsAsync<IOException>(() => resource.ReadAsync("oversized.txt", default));
        Assert.Equal("The file exceeds the configured read limit.", refused.Message);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            resource.WriteNewAsync("partial.txt", Chunks([6, 7], [8, 9]), default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            resource.ReplaceAsync("destination.txt", [1, 2, 3, 4], default));

        Assert.Equal(new byte[] { 6, 7 }, await File.ReadAllBytesAsync(Path.Combine(root, "partial.txt")));
        Assert.Equal(new byte[] { 5 }, await File.ReadAllBytesAsync(destination));
        Assert.Equal(3, await resource.WriteNewAsync("exact.txt", Chunks([1, 2], [3]), default));
        await resource.ReplaceAsync("destination.txt", [4, 5, 6], default);
        Assert.Equal(new byte[] { 1, 2, 3 }, (await resource.ReadAsync("exact.txt", default)).ToArray());
        Assert.Equal(new byte[] { 4, 5, 6 }, (await resource.ReadAsync("destination.txt", default)).ToArray());
        Assert.Equal(4, Directory.GetFileSystemEntries(root).Length);
    });

    [Fact]
    public Task ACancelledOperationDoesNotCloseTheSharedRoot() => WithResourceAsync(async (root, resource) =>
    {
        using var cancellation = new CancellationTokenSource();
        var existing = Path.Combine(root, "existing.txt");
        await File.WriteAllBytesAsync(existing, [7]);

        var fault = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            resource.WriteNewAsync("interrupted.txt", InterruptedChunks(cancellation), cancellation.Token));
        Assert.Equal(cancellation.Token, fault.CancellationToken);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            resource.ReplaceAsync("existing.txt", [8], cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            resource.ReadAsync("existing.txt", cancellation.Token));

        Assert.Equal(new byte[] { 1, 2 }, (await resource.ReadAsync("interrupted.txt", default)).ToArray());
        Assert.Equal(new byte[] { 7 }, (await resource.ReadAsync("existing.txt", default)).ToArray());
        await resource.ReplaceAsync("interrupted.txt", [9], default);
        Assert.Equal(new byte[] { 9 }, await File.ReadAllBytesAsync(Path.Combine(root, "interrupted.txt")));
        Assert.Equal(2, Directory.GetFileSystemEntries(root).Length);
    });

    private static async IAsyncEnumerable<ImmutableArray<byte>> Chunks(params ImmutableArray<byte>[] chunks)
    {
        foreach (var chunk in chunks)
        {
            await Task.Yield();
            yield return chunk;
        }
    }

    private static async IAsyncEnumerable<ImmutableArray<byte>> InterruptedChunks(CancellationTokenSource cancellation)
    {
        yield return [1, 2];
        await Task.Yield();
        cancellation.Cancel();
        yield return [3];
    }

    private static async Task WithResourceAsync(Func<string, ConfinedFilesystemResource, Task> test)
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            Assert.Throws<PlatformNotSupportedException>(() =>
                new ConfinedFilesystemResource(Path.GetTempPath(), Operations, 3));
            return;
        }

        var directory = Directory.CreateTempSubdirectory("dsharp-filesystem-resource-");
        try
        {
            using var resource = new ConfinedFilesystemResource(directory.FullName, Operations, 3);
            await test(directory.FullName, resource);
        }
        finally { directory.Delete(recursive: true); }
    }
}
