using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DSharp.Runtime;

// Linux x86-64 UAPI values from asm/unistd_64.h, fcntl.h and openat2.h.
internal static class ConfinedFilesystemPaths
{
    internal const ulong PathOnly = 0x200000, DirectoryOnly = 0x10000, CloseOnExec = 0x80000;
    internal const string ReplacementStagePrefix = ".dsharp-replacement-";
    private const ulong BeneathRoot = 0x08, NoSymbolicLinks = 0x04, NoMountCrossings = 0x01;
    private const ulong WriteOnly = 0x01, Create = 0x40, Exclusive = 0x80, OwnerReadWrite = 0x180;
    private const long OpenAt2SystemCall = 437;
    private const int CurrentDirectory = -100;
    internal const int NotImplemented = 38;

    internal static void RequireLinuxX64()
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw Unsupported();
    }

    internal static SafeFileHandle? OpenRoot(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        if (!Path.IsPathFullyQualified(directory) || !IsPathText(directory))
            throw new ArgumentException("The filesystem root must be a valid absolute path.", nameof(directory));

        return OpenPath(CurrentDirectory, directory, PathOnly | DirectoryOnly | CloseOnExec, NoSymbolicLinks, 0);
    }

    internal static SafeFileHandle? OpenBeneath(SafeFileHandle root, string path, ulong flags, ulong mode = 0)
    {
        var held = false;
        try
        {
            root.DangerousAddRef(ref held);
            return OpenPath(root.DangerousGetHandle().ToInt32(), path, flags | CloseOnExec,
                BeneathRoot | NoSymbolicLinks | NoMountCrossings, mode);
        }
        finally
        {
            if (held)
                root.DangerousRelease();
        }
    }

    internal static SafeFileHandle? CreateNewFile(SafeFileHandle root, string name) =>
        OpenBeneath(root, name, WriteOnly | Create | Exclusive, OwnerReadWrite);

    internal static bool IsDirectFileName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name is not ("." or "..") && !name.Contains('/') &&
        !name.StartsWith(ReplacementStagePrefix, StringComparison.OrdinalIgnoreCase) && IsPathText(name);

    internal static bool IsPathText(string path)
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

    private static SafeFileHandle? OpenPath(int directory, string path, ulong flags, ulong resolve, ulong mode)
    {
        var options = new OpenHow(flags, mode, resolve);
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
        return null;
    }

    internal static PlatformNotSupportedException Unsupported() =>
        new("The filesystem capability requires Linux x64 with openat2 and statx.");

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct OpenHow(ulong flags, ulong mode, ulong resolve)
    {
        private readonly ulong flags = flags;
        private readonly ulong mode = mode;
        private readonly ulong resolve = resolve;
    }

    [DllImport("libc.so.6", EntryPoint = "syscall", SetLastError = true)]
    private static extern long OpenAt2(long number, int directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        in OpenHow options, nuint size);
}
