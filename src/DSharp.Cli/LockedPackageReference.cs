using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

internal sealed record LockedPackageReference(string LockPath, byte[] LockBytes, byte[] ArchiveBytes)
{
    internal const string Id = "DSharp.ManagedProbe";
    internal const string Version = "1.0.0";
    internal const string Framework = "net11.0";
    internal const string ArchiveName = Id + "." + Version + ".nupkg";
    internal const string ManagedAsset = "lib/" + Framework + "/ManagedProbe.dll";
    private const string ReviewedDigest = "b9fde247b3018c83ba08aa3e23684b086575dd6b637ef4364d955971514fbd11";

    internal static LockedPackageReference Read(string reference, string lockPath, string sourceDirectory)
    {
        if (!string.Equals(reference, Id + "@" + Version, StringComparison.Ordinal))
            throw new InvalidDataException($"The approved package is {Id}@{Version}.");

        lockPath = LocalPath(lockPath, "package lock");
        sourceDirectory = LocalPath(sourceDirectory, "package source");
        if (!Directory.Exists(sourceDirectory))
            throw new InvalidDataException("The package source must be an existing local directory.");

        var lockBytes = ReadBoundedFile(lockPath, 4096, "package lock");
        var contentHash = ReadContentHash(lockBytes);
        var archiveBytes = ReadBoundedFile(Path.Combine(sourceDirectory, ArchiveName), 64 * 1024, "approved package archive");
        Inspect(archiveBytes);
        if (!string.Equals(contentHash, Convert.ToBase64String(SHA512.HashData(archiveBytes)), StringComparison.Ordinal))
            throw new InvalidDataException("The package lock content hash does not match the inspected package.");

        return new LockedPackageReference(lockPath, lockBytes, archiveBytes);
    }

    private static void Inspect(byte[] bytes)
    {
        // #527's BCL inspector approved and pinned the complete normalized archive,
        // including its manifest and assembly metadata. Match those bytes before
        // opening the archive or passing a source directory to NuGet.
        if (!string.Equals(ReviewedDigest, Convert.ToHexStringLower(SHA256.HashData(bytes)), StringComparison.Ordinal))
            throw new InvalidDataException("The package does not match the reviewed managed archive digest.");

        using var input = new MemoryStream(bytes, writable: false);
        using var archive = new ZipArchive(input, ZipArchiveMode.Read);
        string[] expectedPaths =
        [
            Id + ".nuspec", "[Content_Types].xml", "_rels/.rels", ManagedAsset,
            "package/services/metadata/core-properties/nuget.psmdcp",
        ];
        if (!archive.Entries.Select(entry => entry.FullName).SequenceEqual(expectedPaths, StringComparer.Ordinal))
            throw new InvalidDataException("The package contains unsupported assets for " + Framework + ".");
    }

    private static string ReadContentHash(byte[] bytes)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (!HasProperties(root, 2) || !root.TryGetProperty("version", out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var lockVersion) || lockVersion != 1 ||
                !root.TryGetProperty("dependencies", out var frameworks))
                throw new InvalidDataException("The package lock must use NuGet lock format version 1.");

            if (!HasProperties(frameworks, 1) || !frameworks.TryGetProperty(Framework, out var dependencies))
                throw new InvalidDataException("The package lock must target only " + Framework + ".");

            if (!HasProperties(dependencies, 1) || !dependencies.TryGetProperty(Id, out var dependency) ||
                !HasProperties(dependency, 4) || !EqualsText(dependency, "type", "Direct") ||
                !EqualsText(dependency, "requested", $"[{Version}, {Version}]") || !EqualsText(dependency, "resolved", Version))
                throw new InvalidDataException($"The package lock must contain only the exact direct package {Id}@{Version}.");

            if (!dependency.TryGetProperty("contentHash", out var hash) || hash.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("The package lock must declare a content hash.");
            return hash.GetString()!;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("The package lock is not valid JSON.", error);
        }
    }

    private static bool EqualsText(JsonElement item, string name, string expected) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.ValueEquals(expected);

    private static bool HasProperties(JsonElement item, int count) =>
        item.ValueKind == JsonValueKind.Object && item.EnumerateObject().Count() == count;

    private static string LocalPath(string path, string description)
    {
        if (path.Contains("://", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal) ||
            path.StartsWith(@"\\", StringComparison.Ordinal))
            throw new InvalidDataException($"The {description} must be a local path.");
        try { return Path.GetFullPath(path); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException)
        {
            throw new InvalidDataException($"The {description} must be a valid local path.", error);
        }
    }

    private static byte[] ReadBoundedFile(string path, int limit, string description)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length is <= 0 || file.Length > limit)
                throw new InvalidDataException($"The {description} is missing, empty or exceeds {limit} bytes.");

            using var input = file.OpenRead();
            var length = input.Length;
            if (length is <= 0 || length > limit)
                throw new InvalidDataException($"The {description} is empty or exceeds {limit} bytes.");
            var bytes = new byte[(int)length];
            input.ReadExactly(bytes);
            if (input.ReadByte() != -1)
                throw new InvalidDataException($"The {description} changed while being read.");
            return bytes;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"Cannot read the {description}.", error);
        }
    }
}
