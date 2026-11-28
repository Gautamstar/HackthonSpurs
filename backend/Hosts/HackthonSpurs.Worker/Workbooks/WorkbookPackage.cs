using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using HackthonSpurs.Documents.Storage;
using HackthonSpurs.Resources;
using HackthonSpurs.Worker.Processing;

namespace HackthonSpurs.Worker.Workbooks;

/// <summary>Read selected inert OOXML parts by package path, never by filesystem or network URI.</summary>
internal sealed class WorkbookPackage
{
    private static readonly string[] ActiveParts = WorkbookFormat.ActiveParts.Split('|');
    private static readonly string[] ActiveTypes = WorkbookFormat.ActiveContentTypes.Split('|');
    private readonly ZipArchive archive;
    private readonly CancellationToken ct;
    private long readBytes;

    /// <summary>Validate archive bounds, reject known active components and require the XLSX manifest main part.</summary>
    /// <param name="archive">ZIP package supplied as an in-memory, hash-verified original.</param>
    /// <param name="ct">Current job's cancellation signal.</param>
    internal WorkbookPackage(ZipArchive archive, CancellationToken ct)
    {
        this.archive = archive;
        this.ct = ct;
        if (archive.Entries.Count > Policy.MaxZipEntries ||
            archive.Entries.Sum(entry => (decimal)entry.Length) > Policy.MaxExpandedBytes) throw new WorkbookReadFailure(budget: true);
        if (!OfficePackage.IsBounded(archive) ||
            archive.Entries.Any(entry => ActiveParts.Any(value => entry.FullName.Contains(value, StringComparison.OrdinalIgnoreCase))))
            throw new WorkbookReadFailure();
        var manifest = LoadMetadata(FileFormat.OfficeManifest);
        XNamespace ns = FileFormat.ContentTypesNamespace;
        if (manifest.Name != ns + FileFormat.ContentTypes ||
            manifest.Elements().Any(node => ActiveTypes.Any(type =>
                ((string?)node.Attribute(FileFormat.ContentType))?.Contains(type, StringComparison.OrdinalIgnoreCase) == true)) ||
            manifest.Elements(ns + FileFormat.Override).Count(node =>
                (string?)node.Attribute(FileFormat.PartName) == "/" + FileFormat.WorkbookPart &&
                (string?)node.Attribute(FileFormat.ContentType) == Media.Workbook + FileFormat.MainXml) != 1)
            throw new WorkbookReadFailure();
    }

    /// <summary>Load a small XML metadata document at the specified internal package path.</summary>
    internal XElement LoadMetadata(string path)
    {
        using var xml = OpenXml(path, Policy.MaxContentTypes);
        return XDocument.Load(xml).Root ?? throw new WorkbookReadFailure();
    }

    /// <summary>Resolve a workbook relationship to a present, unambiguous internal XML part.</summary>
    /// <param name="target">Exact Target attribute of a recognized internal workbook relationship.</param>
    internal string Resolve(string target)
    {
        var path = target.StartsWith('/') ? target[1..] : WorkbookFormat.PartsDirectory + target;
        if (target.Length == 0 || target.IndexOfAny(['\\', ':', '?', '#', '%']) >= 0 || target.Any(char.IsControl) ||
            path.Split('/').Any(part => part.Length == 0 || part is FileFormat.OfficeCurrentSegment or FileFormat.OfficeParentSegment) ||
            !path.EndsWith(FileFormat.OfficeXmlSuffix, StringComparison.Ordinal) ||
            archive.GetEntry(path) is not { Name.Length: > 0 }) throw new WorkbookReadFailure();
        return path;
    }

    /// <summary>Read the named ZIP entry within actual bytes and CRC bounds, then open it as inert XML.</summary>
    /// <param name="path">Exact package-relative entry key, never a URI.</param>
    /// <param name="limit">Maximum bytes and decoded XML characters for this part.</param>
    internal XmlReader OpenXml(string path, int limit)
    {
        ct.ThrowIfCancellationRequested();
        var part = archive.GetEntry(path);
        if (part is null || part.Length <= 0) throw new WorkbookReadFailure();
        if (part.Length > limit || part.Length > Policy.MaxWorkbookReadBytes - readBytes)
            throw new WorkbookReadFailure(budget: true);
        var bytes = new byte[(int)part.Length];
        using var uncompressed = part.Open();
        int offset = 0;
        while (offset < bytes.Length)
        {
            ct.ThrowIfCancellationRequested();
            int length = Math.Min(Policy.StreamBuffer, bytes.Length - offset);
            uncompressed.ReadExactly(bytes.AsSpan(offset, length));
            offset += length;
        }
        if (uncompressed.ReadByte() != -1 || !ZipChecksum.Matches(bytes, part.Crc32)) throw new WorkbookReadFailure();
        readBytes += bytes.Length;
        return OfficePackage.OpenXml(new MemoryStream(bytes, writable: false), limit);
    }
}
