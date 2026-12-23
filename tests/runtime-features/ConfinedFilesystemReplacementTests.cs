using System.Collections.Immutable;
using System.Runtime.InteropServices;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfinedFilesystemReplacementTests
{
    [Fact]
    public Task RepeatPublishesCompleteBytesWhileTheOldReaderKeepsItsFile() => WithRootAsync(async (root, replacer) =>
    {
        var destination = Path.Combine(root, "résumé.txt");
        await File.WriteAllBytesAsync(destination, [1, 2, 3]);
        using var original = File.OpenRead(destination);
        using var reader = new ConfinedFilesystemReader(root, 4);
        ImmutableArray<byte> replacement = [4, 5, 6, 7];

        await replacer.ReplaceAsync("résumé.txt", replacement);
        Assert.Equal(replacement.ToArray(), (await reader.ReadAsync("résumé.txt")).ToArray());
        await replacer.ReplaceAsync("résumé.txt", replacement);

        using var saved = new MemoryStream();
        await original.CopyToAsync(saved);
        Assert.Equal(new byte[] { 1, 2, 3 }, saved.ToArray());
        Assert.Equal(replacement.ToArray(), (await reader.ReadAsync("résumé.txt")).ToArray());
        Assert.Equal(destination, Assert.Single(Directory.GetFileSystemEntries(root)));
    });

    [Fact]
    public Task ConcurrentReplacementsOwnIndependentFiles() => WithRootAsync(async (root, replacer) =>
    {
        await Task.WhenAll(replacer.ReplaceAsync("first.txt", [1, 2]), replacer.ReplaceAsync("second.txt", [3, 4]));

        Assert.Equal(new byte[] { 1, 2 }, await File.ReadAllBytesAsync(Path.Combine(root, "first.txt")));
        Assert.Equal(new byte[] { 3, 4 }, await File.ReadAllBytesAsync(Path.Combine(root, "second.txt")));
        Assert.Equal(2, Directory.GetFileSystemEntries(root).Length);
    });

    [Fact]
    public Task FailedPublicationCleansItsStageAndLeavesTheDestinationIntact() => WithRootAsync(async (root, replacer) =>
    {
        var existing = Directory.CreateDirectory(Path.Combine(root, "destination")).FullName;
        var child = Path.Combine(existing, "child.txt");
        await File.WriteAllBytesAsync(child, [8]);

        var error = await Assert.ThrowsAsync<IOException>(() => replacer.ReplaceAsync("destination", [1, 2]));
        Assert.Equal("The filesystem capability could not replace the file.", error.Message);
        Assert.Equal(new byte[] { 8 }, await File.ReadAllBytesAsync(child));
        Assert.Equal(existing, Assert.Single(Directory.GetFileSystemEntries(root)));

        await replacer.ReplaceAsync("valid.txt", []);
        Assert.Empty(await File.ReadAllBytesAsync(Path.Combine(root, "valid.txt")));
        Assert.Equal(2, Directory.GetFileSystemEntries(root).Length);
    });

    [Fact]
    public Task RejectsInvalidInputsAndCancellationBeforeCreatingAStage() => WithRootAsync(async (root, replacer) =>
    {
        await Assert.ThrowsAsync<ArgumentException>(() => replacer.ReplaceAsync("nested/file.txt", [1]));
        await Assert.ThrowsAsync<ArgumentException>(() => replacer.ReplaceAsync(Path.Combine(root, "absolute.txt"), [1]));
        await Assert.ThrowsAsync<ArgumentException>(() => replacer.ReplaceAsync(".DSHARP-REPLACEMENT-RESERVED", [1]));
        await Assert.ThrowsAsync<ArgumentException>(() => replacer.ReplaceAsync("report.txt", default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => replacer.ReplaceAsync("report.txt", [1, 2, 3, 4, 5]));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            replacer.ReplaceAsync("report.txt", [1], cancellation.Token));
        Assert.Empty(Directory.GetFileSystemEntries(root));
    });

    private static async Task WithRootAsync(Func<string, ConfinedFilesystemReplacer, Task> test)
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            Assert.Throws<PlatformNotSupportedException>(() => new ConfinedFilesystemReplacer(Path.GetTempPath(), 4));
            return;
        }

        var fixture = Directory.CreateTempSubdirectory("dsharp-confined-replace-").FullName;
        try
        {
            using var replacer = new ConfinedFilesystemReplacer(fixture, 4);
            await test(fixture, replacer);
        }
        finally
        {
            Directory.Delete(fixture, recursive: true);
        }
        Assert.False(Directory.Exists(fixture));
    }
}
