using System.Runtime.InteropServices;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfinedFilesystemReaderTests
{
    [Fact]
    public Task ReadsNestedFileAndReturnsIndependentBytes() => WithRootAsync(4, async (root, reader) =>
    {
        var nested = Directory.CreateDirectory(Path.Combine(root, "reports")).FullName;
        var file = Path.Combine(nested, "résumé.txt");
        await File.WriteAllBytesAsync(file, [1, 2, 3, 4]);

        var saved = await reader.ReadAsync("reports/résumé.txt");
        await File.WriteAllBytesAsync(file, [9]);

        Assert.Equal(new byte[] { 1, 2, 3, 4 }, saved.ToArray());
        Assert.Equal(new byte[] { 9 }, (await reader.ReadAsync("reports/résumé.txt")).ToArray());
    });

    [Fact]
    public Task DeniesOrdinaryEntriesOutsideItsReadPolicy() => WithRootAsync(8, async (root, reader) =>
    {
        var report = Path.Combine(root, "report.txt");
        await File.WriteAllBytesAsync(report, [7, 8]);
        Directory.CreateDirectory(Path.Combine(root, "folder"));
        File.CreateSymbolicLink(Path.Combine(root, "shortcut"), "report.txt");
        await File.WriteAllBytesAsync(Path.Combine(root, "..", "other-report.txt"), [9]);

        await Assert.ThrowsAsync<ArgumentException>(() => reader.ReadAsync(report));
        foreach (var name in new[] { "missing.txt", "folder", "shortcut", "../other-report.txt" })
        {
            var error = await Assert.ThrowsAsync<IOException>(() => reader.ReadAsync(name));
            Assert.Equal("The filesystem capability could not read the file.", error.Message);
        }
        Assert.Equal(new byte[] { 7, 8 }, (await reader.ReadAsync("report.txt")).ToArray());
    });

    [Fact]
    public Task RejectionAndCancellationLeaveAnIndependentReadAvailable() => WithRootAsync(2, async (root, reader) =>
    {
        await File.WriteAllBytesAsync(Path.Combine(root, "large.txt"), [1, 2, 3]);
        await File.WriteAllBytesAsync(Path.Combine(root, "first.txt"), [4]);
        await File.WriteAllBytesAsync(Path.Combine(root, "second.txt"), [5, 6]);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        var error = await Assert.ThrowsAsync<IOException>(() => reader.ReadAsync("large.txt"));
        Assert.Equal("The file exceeds the configured read limit.", error.Message);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadAsync("first.txt", cancelled.Token));

        var results = await Task.WhenAll(reader.ReadAsync("first.txt"), reader.ReadAsync("second.txt"));
        Assert.Equal(new byte[] { 4 }, results[0].ToArray());
        Assert.Equal(new byte[] { 5, 6 }, results[1].ToArray());
    });

    [Fact]
    public Task ADisposedCapabilityCannotOpenAnotherFile() => WithRootAsync(1, async (root, reader) =>
    {
        await File.WriteAllBytesAsync(Path.Combine(root, "report.txt"), [1]);
        reader.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.ReadAsync("report.txt"));
    });

    private static async Task WithRootAsync(int limit, Func<string, ConfinedFilesystemReader, Task> test)
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            Assert.Throws<PlatformNotSupportedException>(() => new ConfinedFilesystemReader(Path.GetTempPath(), limit));
            return;
        }

        var fixture = Directory.CreateTempSubdirectory("dsharp-confined-read-").FullName;
        try
        {
            var root = Directory.CreateDirectory(Path.Combine(fixture, "allowed")).FullName;
            using var reader = new ConfinedFilesystemReader(root, limit);
            await test(root, reader);
        }
        finally
        {
            Directory.Delete(fixture, recursive: true);
        }
        Assert.False(Directory.Exists(fixture));
    }
}
