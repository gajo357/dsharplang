using System.Collections.Immutable;
using Microsoft.Win32.SafeHandles;

namespace DSharp.Runtime;

[Flags]
internal enum ConfinedFilesystemOperations
{
    Read = 1,
    Create = 2,
    Replace = 4,
}

// One checked host owns the root. Each operation owns only its acquired files.
internal sealed class ConfinedFilesystemResource : IDisposable
{
    private const ConfinedFilesystemOperations SupportedOperations =
        ConfinedFilesystemOperations.Read | ConfinedFilesystemOperations.Create | ConfinedFilesystemOperations.Replace;

    private readonly SafeFileHandle root;
    private readonly ConfinedFilesystemOperations operations;
    private readonly int maximumBytes;

    internal ConfinedFilesystemResource(string directory, ConfinedFilesystemOperations operations, int maximumBytes)
    {
        if (operations == 0 || (operations & ~SupportedOperations) != 0)
            throw new ArgumentOutOfRangeException(nameof(operations), "The filesystem capability requires supported operations.");

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        ConfinedFilesystemPaths.RequireLinuxX64();
        root = ConfinedFilesystemPaths.OpenRoot(directory) ??
            throw new IOException("The filesystem capability could not open the configured directory.");
        this.operations = operations;
        this.maximumBytes = maximumBytes;
    }

    internal Task<ImmutableArray<byte>> ReadAsync(string relativePath, CancellationToken cancellationToken)
    {
        RequireAllowed(ConfinedFilesystemOperations.Read, cancellationToken);
        return ConfinedFilesystemReader.ReadAsync(root, maximumBytes, relativePath, cancellationToken);
    }

    internal Task<int> WriteNewAsync(string fileName, IAsyncEnumerable<ImmutableArray<byte>> chunks,
        CancellationToken cancellationToken)
    {
        RequireAllowed(ConfinedFilesystemOperations.Create, cancellationToken);
        return ConfinedFilesystemWriter.WriteNewAsync(root, maximumBytes, fileName, chunks, cancellationToken);
    }

    internal Task ReplaceAsync(string fileName, ImmutableArray<byte> contents, CancellationToken cancellationToken)
    {
        RequireAllowed(ConfinedFilesystemOperations.Replace, cancellationToken);
        return ConfinedFilesystemReplacer.ReplaceAsync(root, maximumBytes, fileName, contents, cancellationToken);
    }

    private void RequireAllowed(ConfinedFilesystemOperations operation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if ((operations & operation) == 0)
            throw new UnauthorizedAccessException("The operation is not enabled for this filesystem capability.");
    }

    public void Dispose() => root.Dispose();
}
