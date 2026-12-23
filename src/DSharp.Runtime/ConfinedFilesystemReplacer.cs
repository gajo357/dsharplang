using System.Collections.Immutable;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DSharp.Runtime;

// Private atomic publication of one direct file name in a trusted Linux directory.
internal sealed class ConfinedFilesystemReplacer : IDisposable
{
    private const string StagePrefix = ".dsharp-replacement-";
    // Linux octal O_WRONLY, O_CREAT, O_EXCL and S_IRUSR | S_IWUSR.
    private const ulong WriteOnly = 0x01, Create = 0x40, Exclusive = 0x80, OwnerReadWrite = 0x180;

    private readonly SafeFileHandle root;
    private readonly int maximumBytes;

    internal ConfinedFilesystemReplacer(string directory, int maximumBytes)
    {
        ConfinedFilesystemPaths.RequireLinuxX64();
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        root = ConfinedFilesystemPaths.OpenRoot(directory) ?? throw Denied();
        this.maximumBytes = maximumBytes;
    }

    internal async Task ReplaceAsync(string fileName, ImmutableArray<byte> contents,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(fileName) || fileName is "." or ".." || fileName.Contains('/') ||
            fileName.StartsWith(StagePrefix, StringComparison.OrdinalIgnoreCase) || !ConfinedFilesystemPaths.IsPathText(fileName))
            throw new ArgumentException("The replacement requires one direct file name.", nameof(fileName));
        if (contents.IsDefault)
            throw new ArgumentException("The replacement requires initialized bytes.", nameof(contents));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(contents.Length, maximumBytes, nameof(contents));

        using var directory = ConfinedFilesystemPaths.OpenBeneath(root, ".",
            ConfinedFilesystemPaths.PathOnly | ConfinedFilesystemPaths.DirectoryOnly) ?? throw Denied();
        var stageName = StagePrefix + Guid.NewGuid().ToString("N");
        var stage = ConfinedFilesystemPaths.OpenBeneath(directory, stageName, WriteOnly | Create | Exclusive,
            OwnerReadWrite) ?? throw Denied();

        Exception failure;
        try
        {
            using (stage)
            {
                await RandomAccess.WriteAsync(stage, contents.AsMemory(), 0, cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (RenameAt(directory, stageName, directory, fileName) != 0)
                throw Denied();
            return;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            failure = Denied();
        }
        catch (Exception error)
        {
            failure = error;
        }

        if (UnlinkAt(directory, stageName, 0) != 0)
            failure = new AggregateException(failure, new IOException("The filesystem capability could not remove its stage."));
        ExceptionDispatchInfo.Throw(failure);
    }

    public void Dispose() => root.Dispose();

    private static IOException Denied() => new("The filesystem capability could not replace the file.");

    [DllImport("libc.so.6", EntryPoint = "renameat", SetLastError = true)]
    private static extern int RenameAt(SafeFileHandle oldDirectory, [MarshalAs(UnmanagedType.LPUTF8Str)] string oldName,
        SafeFileHandle newDirectory, [MarshalAs(UnmanagedType.LPUTF8Str)] string newName);

    [DllImport("libc.so.6", EntryPoint = "unlinkat", SetLastError = true)]
    private static extern int UnlinkAt(SafeFileHandle directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags);
}
