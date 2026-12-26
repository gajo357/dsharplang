using System.Collections.Immutable;
using Microsoft.Win32.SafeHandles;

namespace DSharp.Runtime;

// Private direct creation in a trusted Linux directory. Completed writes are visible as they happen.
internal sealed class ConfinedFilesystemWriter : IDisposable
{
    private readonly SafeFileHandle root;
    private readonly int maximumBytes;

    internal ConfinedFilesystemWriter(string directory, int maximumBytes)
    {
        ConfinedFilesystemPaths.RequireLinuxX64();
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        root = ConfinedFilesystemPaths.OpenRoot(directory) ?? throw Denied();
        this.maximumBytes = maximumBytes;
    }

    internal Task<int> WriteNewAsync(string fileName, IAsyncEnumerable<ImmutableArray<byte>> chunks,
        CancellationToken cancellationToken = default) =>
        WriteNewAsync(root, maximumBytes, fileName, chunks, cancellationToken);

    internal static async Task<int> WriteNewAsync(SafeFileHandle root, int maximumBytes, string fileName,
        IAsyncEnumerable<ImmutableArray<byte>> chunks, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!ConfinedFilesystemPaths.IsDirectFileName(fileName))
            throw new ArgumentException("The write requires one direct file name.", nameof(fileName));
        ArgumentNullException.ThrowIfNull(chunks);

        using var file = ConfinedFilesystemPaths.CreateNewFile(root, fileName) ?? throw Denied();
        var bytesWritten = 0;
        try
        {
            await foreach (var chunk in chunks.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (chunk.IsDefaultOrEmpty)
                    throw new ArgumentException("Each write chunk must contain initialized bytes.", nameof(chunks));
                if (chunk.Length > maximumBytes - bytesWritten)
                    throw new ArgumentOutOfRangeException(nameof(chunks), "The file exceeds the configured write limit.");

                await RandomAccess.WriteAsync(file, chunk.AsMemory(), bytesWritten, cancellationToken).ConfigureAwait(false);
                bytesWritten += chunk.Length;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw Denied();
        }

        return bytesWritten;
    }

    public void Dispose() => root.Dispose();

    private static IOException Denied() => new("The filesystem capability could not write the file.");
}
