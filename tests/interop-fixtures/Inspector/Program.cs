using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

const string manifest = "DSharp.ManagedProbe.nuspec";
const string library = "lib/net11.0/ManagedProbe.dll";
const string types = "[Content_Types].xml";
const string relationships = "_rels/.rels";
const string properties = "package/services/metadata/core-properties/nuget.psmdcp";
var expectedPaths = new[] { manifest, library, types, relationships, properties };
var timestamp = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

if (args is not ([ "normalize", _, _ ] or [ "inspect", _, _ ]))
{
    Console.Error.WriteLine("Use normalize <packed fixture> <new archive> or inspect <normalized fixture> <digest file>.");
    return 2;
}

try
{
    var entries = ReadFixture(args[1]);
    if (args[0] == "normalize")
    {
        var canonical = NormalizeMetadata(entries);
        using var output = new FileStream(args[2], FileMode.CreateNew, FileAccess.Write);
        using var archive = new ZipArchive(output, ZipArchiveMode.Create);
        foreach (var (path, bytes) in canonical.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var entry = archive.CreateEntry(path, CompressionLevel.NoCompression);
            entry.LastWriteTime = timestamp;
            entry.ExternalAttributes = unchecked((int)0x81A40000);
            using var stream = entry.Open();
            stream.Write(bytes);
        }
    }
    else
    {
        var canonical = NormalizeMetadata(entries);
        Require(entries.All(pair => pair.Value.AsSpan().SequenceEqual(canonical[pair.Key])),
            "Fixture metadata is not normalized.");
        using var digestFile = OpenRegularFile(args[2], 65);
        using var digestReader = new StreamReader(digestFile);
        var expected = digestReader.ReadToEnd().Trim();
        using var input = OpenRegularFile(args[1], 64 * 1024);
        var actual = Convert.ToHexStringLower(SHA256.HashData(input));
        Require(actual == expected, "The managed fixture digest does not match the reviewed pin.");
        Console.WriteLine(actual);
    }
    return 0;
}
catch (Exception error) when (error is IOException or InvalidDataException or XmlException or BadImageFormatException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

Dictionary<string, byte[]> ReadFixture(string path)
{
    using var input = OpenRegularFile(path, 64 * 1024);
    using var archive = new ZipArchive(input, ZipArchiveMode.Read);
    Require(archive.Entries.Count == expectedPaths.Length, "Unexpected package entry count.");
    var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    foreach (var entry in archive.Entries)
    {
        Require(expectedPaths.Contains(entry.FullName, StringComparer.Ordinal) && !entries.ContainsKey(entry.FullName),
            "Unexpected or duplicate package entry.");
        var unixKind = (entry.ExternalAttributes >> 16) & 0xF000;
        Require(unixKind is 0 or 0x8000 && (entry.ExternalAttributes & 0x18) == 0,
            "A package entry must be a regular file.");
        var limit = entry.FullName == library ? 16 * 1024 : 4096;
        Require(entry.Length is > 0 && entry.Length <= limit, "A package entry exceeds its size bound.");
        using var stream = entry.Open();
        var bytes = new byte[checked((int)entry.Length)];
        stream.ReadExactly(bytes);
        Require(stream.ReadByte() == -1, "A package entry exceeds its declared size.");
        entries.Add(entry.FullName, bytes);
    }

    using var pe = new PEReader(new MemoryStream(entries[library], writable: false));
    Require(pe.HasMetadata && pe.PEHeaders.CorHeader is { Flags: CorFlags.ILOnly },
        "The fixture must be a pure managed assembly.");
    var metadata = pe.GetMetadataReader();
    Require(metadata.IsAssembly && metadata.GetString(metadata.GetAssemblyDefinition().Name) == "ManagedProbe"
        && metadata.GetAssemblyDefinition().Version == new Version(1, 0, 0, 0)
        && metadata.AssemblyFiles.Count == 0 && metadata.GetTableRowCount(TableIndex.ModuleRef) == 0,
        "Unexpected managed assembly identity or external module.");
    Require(metadata.AssemblyReferences.Select(reference => metadata.GetString(metadata.GetAssemblyReference(reference).Name))
        .SequenceEqual(new[] { "System.Runtime" }), "Unexpected managed assembly dependency.");
    return entries;
}

Dictionary<string, byte[]> NormalizeMetadata(Dictionary<string, byte[]> entries)
{
    var result = new Dictionary<string, byte[]>(entries, StringComparer.Ordinal);
    result[manifest] = CheckedXml(entries[manifest], """
        <package xmlns="http://schemas.microsoft.com/packaging/2012/06/nuspec.xsd">
          <metadata>
            <id>DSharp.ManagedProbe</id>
            <version>1.0.0</version>
            <authors>ManagedProbe</authors>
            <description>A fixed managed fixture for DSharp interop tests.</description>
            <repository type="git" />
            <dependencies><group targetFramework="net11.0" /></dependencies>
          </metadata>
        </package>
        """);
    result[types] = CheckedXml(entries[types], """
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml" />
          <Default Extension="psmdcp" ContentType="application/vnd.openxmlformats-package.core-properties+xml" />
          <Default Extension="dll" ContentType="application/octet" />
          <Default Extension="nuspec" ContentType="application/octet" />
        </Types>
        """);
    result[relationships] = CheckedXml(entries[relationships], """
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Type="http://schemas.microsoft.com/packaging/2010/07/manifest" Target="/DSharp.ManagedProbe.nuspec" Id="manifest" />
          <Relationship Type="http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties" Target="/package/services/metadata/core-properties/nuget.psmdcp" Id="properties" />
        </Relationships>
        """, root =>
        {
            foreach (var relationship in root.Elements())
            {
                var id = relationship.Attribute("Id");
                Require(id is not null, "A package relationship is missing its ID.");
                id!.Value = (string?)relationship.Attribute("Target") == "/" + manifest ? "manifest" : "properties";
            }
        });
    result[properties] = CheckedXml(entries[properties], """
        <coreProperties xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:dcterms="http://purl.org/dc/terms/" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns="http://schemas.openxmlformats.org/package/2006/metadata/core-properties">
          <dc:creator>ManagedProbe</dc:creator>
          <dc:description>A fixed managed fixture for DSharp interop tests.</dc:description>
          <dc:identifier>DSharp.ManagedProbe</dc:identifier>
          <version>1.0.0</version>
          <keywords></keywords>
          <lastModifiedBy>DSharp managed fixture</lastModifiedBy>
        </coreProperties>
        """, root =>
        {
            var producer = root.Element(root.Name.Namespace + "lastModifiedBy");
            Require(producer is not null && !producer.HasElements && !producer.HasAttributes, "Invalid fixture producer metadata.");
            producer!.Value = "DSharp managed fixture";
        });
    return result;
}

static byte[] CheckedXml(byte[] raw, string expected, Action<XElement>? normalize = null)
{
    using var reader = XmlReader.Create(new MemoryStream(raw, writable: false), new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = 4096,
        IgnoreWhitespace = true,
    });
    var document = XDocument.Load(reader);
    var root = document.Root ?? throw new InvalidDataException("Missing package metadata root.");
    Require(document.Nodes().Count() == 1, "Unexpected package metadata nodes.");
    normalize?.Invoke(root);
    var canonical = XElement.Parse(expected);
    Require(XNode.DeepEquals(root, canonical), "Unexpected package metadata.");
    return Encoding.UTF8.GetBytes(canonical.ToString(SaveOptions.DisableFormatting));
}

static FileStream OpenRegularFile(string path, long limit)
{
    Require((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0,
        "The fixture archive must be a regular file.");
    var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
    if (stream.Length is > 0 && stream.Length <= limit) return stream;
    stream.Dispose();
    throw new InvalidDataException("The fixture archive exceeds its size bound.");
}

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidDataException(message);
}
