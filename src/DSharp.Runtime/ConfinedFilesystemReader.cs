using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DSharp.Runtime;

// Private Linux x64 read capability. The host supplies a trusted directory and
// a normal procfs mount. Callers supply names relative to the opened directory.
internal sealed class ConfinedFilesystemReader : IDisposable
{
    private readonly SafeFileHandle root;
    private readonly int maximumBytes;

    internal ConfinedFilesystemReader(string directory, int maximumBytes)
    {
        ConfinedFilesystemPaths.RequireLinuxX64();
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);

        root = ConfinedFilesystemPaths.OpenRoot(directory) ?? throw Denied();
        this.maximumBytes = maximumBytes;
    }

    internal Task<ImmutableArray<byte>> ReadAsync(string relativePath, CancellationToken cancellationToken = default) =>
        ReadAsync(root, maximumBytes, relativePath, cancellationToken);

    internal static async Task<ImmutableArray<byte>> ReadAsync(SafeFileHandle root, int maximumBytes,
        string relativePath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath) || !ConfinedFilesystemPaths.IsPathText(relativePath))
            throw new ArgumentException("The file name must be a valid relative path.", nameof(relativePath));

        using var entry = ConfinedFilesystemPaths.OpenBeneath(root, relativePath, ConfinedFilesystemPaths.PathOnly)
            ?? throw Denied();
        RequireRegularFile(entry);
        var bytes = new byte[maximumBytes];
        int count;
        bool tooLarge;
        try
        {
            // Reopen the verified regular file by its live descriptor, never by
            // the caller's original path. The entry remains owned until here.
            var fd = entry.DangerousGetHandle().ToInt32().ToString(CultureInfo.InvariantCulture);
            using var data = File.OpenHandle("/proc/self/fd/" + fd, FileMode.Open, FileAccess.Read, FileShare.ReadWrite,
                FileOptions.Asynchronous);
            using var stream = new FileStream(data, FileAccess.Read, bufferSize: 1, isAsync: true);
            count = await stream.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, cancellationToken)
                .ConfigureAwait(false);
            tooLarge = count == bytes.Length &&
                await stream.ReadAsync(new byte[1], cancellationToken).ConfigureAwait(false) != 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // OS errors can include the configured directory or a physical path.
            throw Denied();
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (tooLarge)
            throw new IOException("The file exceeds the configured read limit.");
        return ImmutableArray.Create(bytes, 0, count);
    }

    public void Dispose() => root.Dispose();

    private static void RequireRegularFile(SafeFileHandle entry)
    {
        try
        {
            var result = Statx(entry, "", EmptyPath, StatType, out var data);
            if (result == 0 &&
                (data.Mask & StatType) != 0 && (data.Mode & FileTypeMask) == RegularFile)
                return;
            if (result < 0 && Marshal.GetLastPInvokeError() == ConfinedFilesystemPaths.NotImplemented)
                throw ConfinedFilesystemPaths.Unsupported();
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            throw ConfinedFilesystemPaths.Unsupported();
        }
        throw Denied();
    }

    private static IOException Denied() => new("The filesystem capability could not read the file.");

    // Linux statx values and layout from linux/stat.h.
    private const int EmptyPath = 0x1000;
    private const uint StatType = 0x01;
    private const ushort FileTypeMask = 0xf000, RegularFile = 0x8000;

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct FileStat
    {
        [FieldOffset(0)] internal uint Mask;
        [FieldOffset(28)] internal ushort Mode;
    }

    [DllImport("libc.so.6", EntryPoint = "statx", SetLastError = true)]
    private static extern int Statx(SafeFileHandle descriptor, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags, uint mask, out FileStat result);
}
