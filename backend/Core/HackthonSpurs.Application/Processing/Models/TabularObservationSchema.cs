using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Exact, context-specific table profiles; never aliases for arbitrary pages, sheets, or adjacent bands.</summary>
/// <param name="Mapping">Recognized header-to-field mappings for this particular source family.</param>
/// <param name="Anchors">Required header names that independently identify the table family.</param>
/// <param name="Identities">Fields whose located values must be usable before a row can be typed.</param>
/// <param name="Material">Whether a row explicitly represents a component in a manufacturing export.</param>
internal sealed record TabularObservationSchema(Dictionary<string, string> Mapping, string[] Anchors,
    string[] Identities, bool Material = false)
{
    private static readonly TabularObservationSchema[] Csv =
    [
        Schema(TabularSchemas.CustomerMaster, TabularSchemas.CustomerAnchors, [TabularSchemas.CustomerIdentity, TabularSchemas.CustomerName]),
        Schema(TabularSchemas.VendorMaster, TabularSchemas.VendorAnchors, [CandidateFields.SupplierId, CandidateFields.Supplier]),
        Schema(TabularSchemas.ErpBom, TabularSchemas.ErpBomAnchors,
            [CandidateFields.PartId, CandidateFields.ProductId, TrackerWire.Revision, CandidateFields.LineId], material: true)
    ];

    private static readonly TabularObservationSchema[] Workbook =
    [
        Schema(TabularSchemas.InvoiceRegister, TabularSchemas.InvoiceAnchors, [CandidateFields.InvoiceNumber, CandidateFields.SupplierId]),
        Schema(TabularSchemas.ApprovedSupplierRegister, TabularSchemas.ApprovedSupplierAnchors, [CandidateFields.SupplierId, CandidateFields.Supplier]),
        Schema(TabularSchemas.DrawingRegister, TabularSchemas.DrawingAnchors, [TabularSchemas.DrawingIdentity, TrackerWire.Revision, CandidateFields.PartId]),
        Schema(TabularSchemas.RoutingRegister, TabularSchemas.RoutingAnchors, [TabularSchemas.OperationIdentity, CandidateLexicon.Description])
    ];

    /// <summary>Return a unique schema only for contiguous, independently anchored literal headings in the specified lane.</summary>
    internal static TabularObservationSchema? Find(ObservationEvidence[] labels, bool workbook)
    {
        if (labels.Length is < 3 or > Policy.MaxCandidateHeadingColumns) return null;
        HashSet<string> keys = new(StringComparer.OrdinalIgnoreCase);
        int? previous = null;
        foreach (var heading in labels)
        {
            var column = heading.Locator.Column;
            string name = heading.Excerpt.Trim();
            if (column is null || previous is not null && column != previous + 1 || name.Length == 0 ||
                !keys.Add(name) || workbook && heading.CellSource != WorkbookFormat.Literal) return null;
            previous = column;
        }
        var matched = (workbook ? Workbook : Csv).Where(schema => schema.Anchors.All(keys.Contains)).Take(2).ToArray();
        return matched is [var schema] ? schema : null;
    }

    /// <summary>Read the schema's fixed resource mappings and exact mandatory labels.</summary>
    private static TabularObservationSchema Schema(string mapping, string anchors, string[] identities, bool material = false) =>
        new(mapping.Split('|').Select(item => item.Split('=', 2))
            .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.OrdinalIgnoreCase),
            anchors.Split('|'), identities, material);
}
