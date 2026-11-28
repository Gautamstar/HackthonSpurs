using System.Xml.Linq;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Worker.Workbooks;

/// <summary>Workbook layout in the original tab order without inferring a tab from a ZIP entry name.</summary>
/// <param name="Namespace">SpreadsheetML vocabulary used by the workbook.</param>
/// <param name="Sheets">Original sheet names, visibility and related XML parts.</param>
/// <param name="SharedStrings">Selected string table part, when the workbook defines one.</param>
internal sealed record WorkbookLayout(XNamespace Namespace, IReadOnlyList<WorkbookSheet> Sheets, string? SharedStrings)
{
    /// <summary>Read workbook tabs and match their exact internal relationships in package.</summary>
    internal static WorkbookLayout Load(WorkbookPackage package)
    {
        var workbook = package.LoadMetadata(FileFormat.WorkbookPart);
        XNamespace ns = workbook.Name.Namespace;
        var prefix = ns.NamespaceName switch
        {
            FileFormat.WorkbookNamespace => FileFormat.OfficeRelationshipTypePrefix,
            FileFormat.StrictWorkbookNamespace => FileFormat.StrictOfficeRelationshipTypePrefix,
            _ => throw new WorkbookReadFailure()
        };
        var sheets = workbook.Elements(ns + WorkbookFormat.Sheets).ToArray();
        if (workbook.Name != ns + FileFormat.WorkbookRoot || sheets.Length != 1) throw new WorkbookReadFailure();
        var relations = ReadRelationships(package, prefix);
        var tabList = new List<WorkbookSheet>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parts = new HashSet<string>(StringComparer.Ordinal);
        XNamespace rel = prefix[..^1];
        foreach (var sheet in sheets[0].Elements())
        {
            if (tabList.Count >= Policy.MaxWorkbookSheets) throw new WorkbookReadFailure(budget: true);
            string? id = (string?)sheet.Attribute(rel + WorkbookFormat.Id);
            string? name = (string?)sheet.Attribute(WorkbookFormat.Name);
            string visibility = (string?)sheet.Attribute(WorkbookFormat.State) ?? WorkbookFormat.Visible;
            if (sheet.Name != ns + Wire.Sheet || name is not { Length: > 0 } || name.Any(char.IsControl) || !names.Add(name) ||
                id is null || !relations.TryGetValue(id, out var relation) || relation.Kind != WorkbookFormat.Worksheet ||
                !parts.Add(relation.Path) || visibility is not (WorkbookFormat.Visible or WorkbookFormat.Hidden or WorkbookFormat.VeryHidden))
                throw new WorkbookReadFailure();
            if (name.Length > Policy.MaxWorkbookSheetName) throw new WorkbookReadFailure(budget: true);
            tabList.Add(new(name, visibility, relation.Path));
        }
        if (tabList.Count == 0) throw new WorkbookReadFailure();
        string? shared = null;
        foreach (var relation in relations.Values.Where(part => part.Kind == WorkbookFormat.SharedStrings))
        {
            if (shared is not null || parts.Contains(relation.Path)) throw new WorkbookReadFailure();
            shared = relation.Path;
        }
        return new(ns, tabList, shared);
    }

    /// <summary>Select only worksheet and shared-string relationships from package in the chosen vocabulary.</summary>
    /// <param name="package">Validated archive with bounded metadata.</param>
    /// <param name="prefix">Expected strict or transitional relationship type namespace.</param>
    private static Dictionary<string, (string Kind, string Path)> ReadRelationships(WorkbookPackage package, string prefix)
    {
        var root = package.LoadMetadata(WorkbookFormat.RelationshipsPart);
        XNamespace ns = FileFormat.OfficeRelationshipsNamespace;
        if (root.Name != ns + FileFormat.OfficeRelationships) throw new WorkbookReadFailure();
        var selected = new Dictionary<string, (string Kind, string Path)>(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var relationship in root.Elements())
        {
            var id = (string?)relationship.Attribute(WorkbookFormat.RelationshipId);
            var type = (string?)relationship.Attribute(FileFormat.OfficeRelationshipType);
            if (relationship.Name != ns + FileFormat.OfficeRelationship || string.IsNullOrEmpty(id) || !ids.Add(id))
                throw new WorkbookReadFailure();
            if (type is null || !type.StartsWith(prefix, StringComparison.Ordinal)) continue;
            var kind = type[prefix.Length..];
            if (kind is not (WorkbookFormat.Worksheet or WorkbookFormat.SharedStrings)) continue;
            var target = (string?)relationship.Attribute(FileFormat.OfficeTarget);
            var mode = (string?)relationship.Attribute(FileFormat.OfficeTargetMode);
            if (target is null || mode is not (null or FileFormat.OfficeInternal)) throw new WorkbookReadFailure();
            selected.Add(id, (kind, package.Resolve(target)));
        }
        return selected;
    }
}

/// <summary>Identify one worksheet tab and its source part without exposing the part path in evidence.</summary>
internal sealed record WorkbookSheet(string Name, string Visibility, string Path);
