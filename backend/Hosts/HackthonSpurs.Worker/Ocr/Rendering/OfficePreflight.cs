using System.Buffers;
using System.IO.Compression;
using System.Xml;
using HackthonSpurs.Documents.Storage;
using HackthonSpurs.Resources;
using HackthonSpurs.Worker.Processing;

namespace HackthonSpurs.Worker.Ocr.Rendering;

/// <summary>Gate LibreOffice on an inert, bounded subset of OOXML; never settle a formula or follow a link.</summary>
internal static class OfficePreflight
{
    private static readonly HashSet<string> Relationships = new(FileFormat.SafeOfficeRelationships.Split('|'), StringComparer.Ordinal);
    private static readonly HashSet<string> UnsupportedElements = new(FileFormat.UnsupportedOfficeMarkup.Split('|'), StringComparer.OrdinalIgnoreCase);
    private static readonly string[] UnsupportedTypes = FileFormat.UnsupportedOfficeTypes.Split('|');

    /// <summary>Inspect a hash-verified package of media within ct before the converter sees it.</summary>
    internal static void RequireSafe(byte[] bytes, string media, CancellationToken ct)
    {
        try
        {
            using var input = new MemoryStream(bytes, writable: false);
            if (OfficePackage.Identify(input, spur: true) != media) throw new RenderFailure(Errors.DocumentNotRenderable.Code);
            input.Position = 0;
            using var archive = new ZipArchive(input);
            foreach (var entry in archive.Entries)
            {
                ct.ThrowIfCancellationRequested();
                if (!PartIsSafe(archive, entry, ct)) throw new RenderFailure(Errors.DocumentNotRenderable.Code);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or NotSupportedException)
        { throw new RenderFailure(Errors.DocumentNotRenderable.Code); }
    }

    /// <summary>Read one bounded ZIP entry, checking its actual size, CRC and supported syntax.</summary>
    private static bool PartIsSafe(ZipArchive archive, ZipArchiveEntry entry, CancellationToken ct)
    {
        if (entry.Name.Length == 0) return entry.Length == 0;
        if (entry.Length is <= 0 or > Policy.MaxOfficePartBytes) return false;
        var ext = Path.GetExtension(entry.Name).ToLowerInvariant();
        if (ext is not (FileFormat.OfficeXmlSuffix or FileFormat.OfficeRelationshipsSuffix or FileFormat.OfficePngSuffix or
            FileFormat.OfficeJpegSuffix or FileFormat.OfficeJpgSuffix)) return false;
        var length = (int)entry.Length;
        var bytes = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            using var data = entry.Open();
            data.ReadExactly(bytes.AsSpan(0, length));
            var part = bytes.AsSpan(0, length);
            if (data.ReadByte() != -1 || !ZipChecksum.Matches(part, entry.Crc32)) return false;
            if (ext == FileFormat.OfficePngSuffix) return part.StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10]);
            if (ext is FileFormat.OfficeJpgSuffix or FileFormat.OfficeJpegSuffix) return part.StartsWith((ReadOnlySpan<byte>)[255, 216, 255]);
            using var xml = new MemoryStream(bytes, 0, length, writable: false);
            return XmlIsSafe(xml, ext == FileFormat.OfficeRelationshipsSuffix, archive, entry.FullName, ct);
        }
        finally { ArrayPool<byte>.Shared.Return(bytes, clearArray: true); }
    }

    /// <summary>Reject active markup anywhere in a part and allow only supported internal package relationships.</summary>
    private static bool XmlIsSafe(Stream part, bool relationships, ZipArchive archive, string path, CancellationToken ct)
    {
        using var reader = OfficePackage.OpenXml(part, Policy.MaxOfficePartBytes);
        while (reader.Read())
        {
            ct.ThrowIfCancellationRequested();
            if (reader.NodeType == XmlNodeType.ProcessingInstruction) return false;
            if (reader.NodeType != XmlNodeType.Element) continue;
            if (UnsupportedElements.Contains(reader.LocalName) || HasDirectReference(reader)) return false;
            if (reader.GetAttribute(FileFormat.ContentType) is { } type &&
                UnsupportedTypes.Any(value => type.Contains(value, StringComparison.OrdinalIgnoreCase))) return false;
            if (!relationships)
            {
                if (reader.NamespaceURI == FileFormat.OfficeRelationshipsNamespace) return false;
                continue;
            }
            if (reader.NamespaceURI != FileFormat.OfficeRelationshipsNamespace) return false;
            if (reader.Depth == 0 && reader.LocalName == FileFormat.OfficeRelationships) continue;
            var kind = SafeRelationshipKind(reader.GetAttribute(FileFormat.OfficeRelationshipType));
            if (reader.Depth != 1 || reader.LocalName != FileFormat.OfficeRelationship ||
                reader.GetAttribute(FileFormat.OfficeTargetMode) is not (null or FileFormat.OfficeInternal) ||
                kind is null ||
                !PresentTarget(archive, path, reader.GetAttribute(FileFormat.OfficeTarget), kind == FileFormat.OfficeImageRelationship))
                return false;
        }
        return true;
    }

    /// <summary>Reject raw resource references or an XML base URI, including prefixed attributes.</summary>
    private static bool HasDirectReference(XmlReader reader)
    {
        bool forbidden = false;
        while (reader.MoveToNextAttribute())
            forbidden |= reader.LocalName is FileFormat.OfficeSourceAttribute or FileFormat.OfficeLinkAttribute ||
                (reader.LocalName == FileFormat.OfficeTargetMode && reader.Value != FileFormat.OfficeInternal) ||
                (reader.LocalName == FileFormat.XmlBase && reader.NamespaceURI == FileFormat.XmlNamespace);
        reader.MoveToElement();
        return forbidden;
    }

    /// <summary>Return the recognized kind of type in the supported standard relationship vocabularies.</summary>
    private static string? SafeRelationshipKind(string? type)
    {
        if (type is null) return null;
        foreach (var prefix in new[] { FileFormat.OfficeRelationshipTypePrefix, FileFormat.StrictOfficeRelationshipTypePrefix,
            FileFormat.PackageRelationshipTypePrefix })
        {
            if (!type.StartsWith(prefix, StringComparison.Ordinal)) continue;
            var kind = type[prefix.Length..];
            return Relationships.Contains(kind) ? kind : null;
        }
        return null;
    }

    /// <summary>Resolve target to a package part of the expected kind using the relationship part as the base.</summary>
    private static bool PresentTarget(ZipArchive archive, string relationshipPath, string? target, bool image)
    {
        if (string.IsNullOrEmpty(target)) return false;
        var path = Uri.UnescapeDataString(target);
        if (path.IndexOfAny(['\\', ':', '?', '#', '%']) >= 0 || path.Any(char.IsControl)) return false;
        int fileSeparator = relationshipPath.LastIndexOf('/');
        int parent = fileSeparator <= 0 ? -1 : relationshipPath.LastIndexOf('/', fileSeparator - 1);
        var parts = new List<string>();
        if (path[0] == '/') path = path[1..];
        else if (parent >= 0) parts.AddRange(relationshipPath[..parent].Split('/'));
        foreach (var part in path.Split('/'))
        {
            if (part.Length == 0) return false;
            if (part == FileFormat.OfficeCurrentSegment) continue;
            if (part != FileFormat.OfficeParentSegment) parts.Add(part);
            else if (parts.Count > 0) parts.RemoveAt(parts.Count - 1);
            else return false;
        }
        if (parts.Count == 0 || archive.GetEntry(string.Join('/', parts)) is not { Name.Length: > 0 } entry) return false;
        var ext = Path.GetExtension(entry.Name).ToLowerInvariant();
        return image ? ext is FileFormat.OfficePngSuffix or FileFormat.OfficeJpegSuffix or FileFormat.OfficeJpgSuffix
            : ext == FileFormat.OfficeXmlSuffix;
    }
}
