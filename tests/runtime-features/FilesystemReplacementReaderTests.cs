using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class FilesystemReplacementReaderTests
{
    private const int AccessDenied = unchecked((int)0x80070005);
    private const int SharingViolation = unchecked((int)0x80070020);

    [Fact]
    public async Task AReaderFinishesOriginalAcrossAnAttemptedStagedReplacement()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-replacement-reader-");
        try
        {
            var destination = Path.Combine(directory.FullName, "document");
            var stage = Path.Combine(directory.FullName, "document.stage");
            var original = "old: the original contents"u8.ToArray();
            var replacement = "new: complete replacement with a different length"u8.ToArray();
            var published = false;
            await File.WriteAllBytesAsync(destination, original);

            // Disable stream buffering so the suffix must be read after publication.
            await using (var originalReader = new FileStream(destination, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, bufferSize: 1, useAsync: true))
            {
                var prefix = new byte[4];
                await originalReader.ReadExactlyAsync(prefix);
                Assert.Equal("old:"u8.ToArray(), prefix);

                await File.WriteAllBytesAsync(stage, replacement);
                try
                {
                    File.Move(stage, destination, overwrite: true);
                    published = true;
                }
                catch (Exception error) when (OperatingSystem.IsWindows() &&
                    error.HResult is AccessDenied or SharingViolation)
                {
                    // Windows can refuse replacement while the destination has an open handle.
                    Assert.Equal(replacement, await File.ReadAllBytesAsync(stage));
                }

                await using var pathReader = File.OpenRead(destination);
                var expected = published ? replacement : original;
                var current = new byte[expected.Length];
                await pathReader.ReadExactlyAsync(current);
                Assert.Equal(expected, current);

                var suffix = new byte[original.Length - prefix.Length];
                await originalReader.ReadExactlyAsync(suffix);
                Assert.Equal(original[prefix.Length..], suffix);

                var eof = new byte[1];
                Assert.Equal(0, await originalReader.ReadAsync(eof));
                Assert.Equal(0, await pathReader.ReadAsync(eof));
            }

            if (!published)
            {
                File.Move(stage, destination, overwrite: true);
                Assert.Equal(replacement, await File.ReadAllBytesAsync(destination));
            }

            File.Delete(destination);
            Assert.Empty(Directory.EnumerateFileSystemEntries(directory.FullName));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
