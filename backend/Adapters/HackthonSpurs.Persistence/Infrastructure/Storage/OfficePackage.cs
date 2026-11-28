using HackthonSpurs.Resources;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace HackthonSpurs.Documents.Storage;

/// <summary>Recognize supported package types and constrain ZIP metadata before parsing Office content.</summary>
public static class OfficePackage
{
    private static readonly (string Part, string Media, string Root, string Namespace, string StrictNamespace)[] Types =
    [
        (FileFormat.WorkbookPart, Media.Workbook, FileFormat.WorkbookRoot, FileFormat.WorkbookNamespace, FileFormat.StrictWorkbookNamespace),
        (FileFormat.WordPart, Media.Word, FileFormat.WordRoot, FileFormat.WordNamespace, FileFormat.StrictWordNamespace),
        (FileFormat.SlidesPart, Media.Slides, FileFormat.SlidesRoot, FileFormat.SlidesNamespace, FileFormat.StrictSlidesNamespace)
    ];

    /// <summary>Identify an Office package from input; include DOCX/PPTX only when spur was selected.</summary>
    public static string? Identify(Stream input, bool spur)
    {
        try
        {
            using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            if (!IsBounded(archive)) return null;
            var manifest = archive.GetEntry(FileFormat.OfficeManifest);
            if (manifest is null || manifest.Length > Policy.MaxContentTypes) return null;
            using var entry = manifest.Open();
            using var reader = OpenXml(entry, Policy.MaxContentTypes);
            XNamespace ns = FileFormat.ContentTypesNamespace;
            var root = XDocument.Load(reader).Root;
            if (root?.Name != ns + FileFormat.ContentTypes) return null;
            var matches = Types.Where(type => archive.GetEntry(type.Part) is not null &&
                root.Elements(ns + FileFormat.Override).Any(item =>
                    (string?)item.Attribute(FileFormat.PartName) == "/" + type.Part &&
                    (string?)item.Attribute(FileFormat.ContentType) == type.Media + FileFormat.MainXml)).ToArray();
            if (matches.Length != 1 || (!spur && matches[0].Media != Media.Workbook)) return null;
            if (spur && archive.Entries.Any(e => e.FullName.EndsWith(FileFormat.OfficeMacro, StringComparison.OrdinalIgnoreCase)))
                return null;
            var match = matches[0];
            using var mainPart = archive.GetEntry(match.Part)!.Open();
            using var main = OpenXml(mainPart, Policy.MaxContentTypes);
            return main.MoveToContent() == XmlNodeType.Element && main.LocalName == match.Root &&
                (main.NamespaceURI == match.Namespace || main.NamespaceURI == match.StrictNamespace) ? match.Media : null;
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or NotSupportedException or EndOfStreamException)
        { return null; }
    }

    /// <summary>Bound declared archive entries and expansion to the supplied maxima, rejecting ambiguous part names.</summary>
    public static bool IsBounded(ZipArchive archive, int maxEntries = Policy.MaxZipEntries, long maxExpandedBytes = Policy.MaxExpandedBytes)
    {
        if (archive.Entries.Count > maxEntries) return false;
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            if (entry.Length < 0 || entry.Length > maxExpandedBytes - total ||
                !ValidPath(entry.FullName) || !paths.Add(entry.FullName)) return false;
            total += entry.Length;
        }
        return true;
    }

    /// <summary>Open input as size-bounded XML with no external resolver or document type declarations.</summary>
    public static XmlReader OpenXml(Stream input, long characterLimit) => XmlReader.Create(input, new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = characterLimit
    });

    /// <summary>Check that name uses unambiguous package-root-relative path segments.</summary>
    private static bool ValidPath(string name)
    {
        if (name.Length == 0 || name.IndexOfAny(['\\', ':', '\0', '?', '#']) >= 0) return false;
        return name.TrimEnd('/').Split('/').All(part => part.Length != 0 && !(part is FileFormat.OfficeCurrentSegment or FileFormat.OfficeParentSegment));
    }
}
