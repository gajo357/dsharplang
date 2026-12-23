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
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw Unsupported();
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        if (!Path.IsPathFullyQualified(directory) || !IsPathText(directory))
            throw new ArgumentException("The filesystem root must be a valid absolute path.", nameof(directory));

        root = OpenPath(CurrentDirectory, directory, PathOnly | DirectoryOnly | CloseOnExec, NoSymbolicLinks);
        this.maximumBytes = maximumBytes;
    }

    internal async Task<ImmutableArray<byte>> ReadAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath) || !IsPathText(relativePath))
            throw new ArgumentException("The file name must be a valid relative path.", nameof(relativePath));

        using var entry = OpenEntry(relativePath);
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
            count = await stream.ReadAtLeastAsync(bytes, bytes.Length, throwIfEndOfStream: false, cancellationToken)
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

    private SafeFileHandle OpenEntry(string path)
    {
        var held = false;
        try
        {
            root.DangerousAddRef(ref held);
            return OpenPath(root.DangerousGetHandle().ToInt32(), path, PathOnly | CloseOnExec,
                BeneathRoot | NoSymbolicLinks | NoMountCrossings);
        }
        finally
        {
            if (held)
                root.DangerousRelease();
        }
    }

    private static bool IsPathText(string path)
    {
        for (var index = 0; index < path.Length; index++)
        {
            var ch = path[index];
            if (ch == '\0' || char.IsLowSurrogate(ch))
                return false;
            if (char.IsHighSurrogate(ch) && (++index == path.Length || !char.IsLowSurrogate(path[index])))
                return false;
        }
        return true;
    }

    private static SafeFileHandle OpenPath(int directory, string path, ulong flags, ulong resolve)
    {
        var options = new OpenHow(flags, 0, resolve);
        try
        {
            var fd = OpenAt2(OpenAt2SystemCall, directory, path, in options, (nuint)Marshal.SizeOf<OpenHow>());
            if (fd >= 0)
                return new SafeFileHandle((nint)fd, ownsHandle: true);
            if (Marshal.GetLastPInvokeError() == NotImplemented)
                throw Unsupported();
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            throw Unsupported();
        }
        throw Denied();
    }

    private static void RequireRegularFile(SafeFileHandle entry)
    {
        try
        {
            var result = Statx(entry, "", EmptyPath, StatType, out var data);
            if (result == 0 &&
                (data.Mask & StatType) != 0 && (data.Mode & FileTypeMask) == RegularFile)
                return;
            if (result < 0 && Marshal.GetLastPInvokeError() == NotImplemented)
                throw Unsupported();
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            throw Unsupported();
        }
        throw Denied();
    }

    private static IOException Denied() => new("The filesystem capability could not read the file.");
    private static PlatformNotSupportedException Unsupported() => new("The filesystem capability requires Linux x64 with openat2 and statx.");

    // Linux x86-64 UAPI values from asm/unistd_64.h, fcntl.h, openat2.h and stat.h.
    private const long OpenAt2SystemCall = 437;
    private const int CurrentDirectory = -100, NotImplemented = 38, EmptyPath = 0x1000;
    private const ulong PathOnly = 0x200000, DirectoryOnly = 0x10000, CloseOnExec = 0x80000;
    private const ulong BeneathRoot = 0x08, NoSymbolicLinks = 0x04, NoMountCrossings = 0x01;
    private const uint StatType = 0x01;
    private const ushort FileTypeMask = 0xf000, RegularFile = 0x8000;

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct OpenHow(ulong flags, ulong mode, ulong resolve)
    {
        private readonly ulong flags = flags;
        private readonly ulong mode = mode;
        private readonly ulong resolve = resolve;
    }

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct FileStat
    {
        [FieldOffset(0)] internal uint Mask;
        [FieldOffset(28)] internal ushort Mode;
    }

    [DllImport("libc.so.6", EntryPoint = "syscall", SetLastError = true)]
    private static extern long OpenAt2(long number, int directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        in OpenHow options, nuint size);

    [DllImport("libc.so.6", EntryPoint = "statx", SetLastError = true)]
    private static extern int Statx(SafeFileHandle descriptor, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags, uint mask, out FileStat result);
}
