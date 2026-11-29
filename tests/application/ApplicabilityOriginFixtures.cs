using System.Globalization;
using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Supply independently cited native source publications to real applicability query logic.</summary>
internal sealed class ApplicabilityOriginFixtures : IApplicabilityReads
{
    internal const string Product = "SYN-ARCH-ROTOR";
    internal const string Revision = "R5";
    internal const string CertificateSheet = "Invented declarations";
    private readonly Dictionary<(Guid, string), ApplicabilityRow> observed = [];

    /// <summary>Parse publication using the real observation interpreter and keep one physical row by original coordinate.</summary>
    internal ApplicabilityRow Store(Guid id, string publication, int row, string? sheet = null)
    {
        var projection = DocumentObservationParser.Project(id, publication, default);
        var exact = projection.Rows.Single(item => item.Locator.Row == row && (sheet is null || item.Locator.Sheet == sheet));
        var reference = new ApplicabilityReference(id, ObservationQueue.Version, new string('a', 64),
            exact.RowKey, exact.Kind, exact.Locator, exact.Label);
        var stored = new ApplicabilityRow(reference, exact.ScopeKey, exact.Fields);
        observed.Add((id, exact.RowKey), stored);
        return stored;
    }

    /// <summary>Inject a quotation with a bad coordinate into the otherwise parsed row, as a noncomparable test control.</summary>
    internal void Replace(ApplicabilityRow row) => observed[(row.Reference.DocumentId, row.Reference.RowKey)] = row;

    /// <inheritdoc />
    public Task<ApplicabilityRow?> RowAsync(Guid receiptId, string rowKey, CancellationToken ct) =>
        Task.FromResult(observed.GetValueOrDefault((receiptId, rowKey)));

    /// <inheritdoc />
    public Task<bool> ReadyAsync(Guid receiptId, CancellationToken ct) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<ApplicabilityWindow> WindowAsync(ApplicabilityIdentity keys, ApplicabilityReference source, string? targetKind,
        Guid? baselineId, bool reverse, int limit, CancellationToken ct) =>
        Task.FromResult(new ApplicabilityWindow([], observed.Values.Where(item => item.Reference.Kind == targetKind &&
            item.Reference.DocumentId != source.DocumentId).Take(limit).ToArray()));

    /// <inheritdoc />
    public Task<IReadOnlyList<ApplicabilityRow>> PhysicalAsync(Guid receiptId, ProductSourceLocation location, int limit,
        CancellationToken ct) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<IReadOnlyList<CandidateAssertion>> SavedAssertionsAsync(ProductSourceRef reference, CancellationToken ct) =>
        throw new NotSupportedException();

    /// <summary>Build the predeclared R5 native BOM with one selected material; origin can be blank or differently labelled.</summary>
    internal static string Bom(Guid id, string? origin = "Canada", string label = "Country of Origin") => Workbook(id, Product,
        [[Product + " Invented rotor - Engineering BOM"], ["Drawing SYN-R5 Rev R5 | Status: Released"],
         ["Line", "Input P/N", "Description", "Qty", "UoM", "Unit cost CAD", "Ext cost CAD", "Supplier", "Supplier ID", "Lot", label],
         [10, "SYN-ARCH-PART", "Invented flange", 1, "EA", 25, 25, "Fictive Metals", "SYN-ARCH-SUP", "SYN-ARCH-LOT", origin],
         ["Costs in CAD per unit"]]);

    /// <summary>Build a similarly cited independent declaration and choose the control country/printed revision.</summary>
    internal static string Declaration(Guid id, string? origin = "China", string revision = Revision, string? second = null)
    {
        List<IReadOnlyList<object?>> rows =
        [
            ["Product", "Revision", "Line", "Part", "Country of Origin", "Document Type", "Valid From", "Valid To",
                "Supplier", "Supplier ID", "Lot"],
            [Product, revision, 10, "SYN-ARCH-PART", origin, "Supplier Declaration", "2000-01-01", "2099-12-31",
                "Fictive Metals", "SYN-ARCH-SUP", "SYN-ARCH-LOT"]
        ];
        if (second is not null) rows.Add([Product, revision, 10, "SYN-ARCH-PART", second, "Supplier Declaration",
            "2000-01-01", "2099-12-31", "Fictive Metals", "SYN-ARCH-SUP", "SYN-ARCH-LOT"]);
        return Workbook(id, CertificateSheet, rows);
    }

    /// <summary>Encode actual immutable native cells and coordinates in an invented result for the specified sheet.</summary>
    private static string Workbook(Guid id, string sheet, IReadOnlyList<IReadOnlyList<object?>> rows) =>
        Workbooks(id, (sheet, rows));

    /// <summary>Encode synthetic visible sheets using exact single-cell locators and native date cells.</summary>
    internal static string Workbooks(Guid id, params (string Name, IReadOnlyList<IReadOnlyList<object?>> Rows)[] sheets) =>
        JsonSerializer.Serialize(new
        {
            documentId = id, version = Wire.Version, readerVersion = Wire.WorkbookVersion,
            fragments = sheets.SelectMany(sheet => sheet.Rows.SelectMany((record, row) =>
                record.Select((cell, column) => new { cell, column }).Where(input => input.cell is not null).Select(input => new
                {
                    method = Wire.Native,
                    text = input.cell is DateOnly date ? date.ToString(ProductWire.IsoDate, CultureInfo.InvariantCulture) :
                        Convert.ToString(input.cell, CultureInfo.InvariantCulture),
                    locator = new { kind = Wire.Cells, sheet = sheet.Name, range = $"{(char)('A' + input.column)}{row + 1}" },
                    cell = new
                    {
                        kind = input.cell is DateOnly ? WorkbookFormat.Date :
                            input.cell is string ? WorkbookFormat.Text : WorkbookFormat.Number,
                        source = WorkbookFormat.Literal
                    }
                }))),
            workbook = new { sheets = sheets.Select(sheet => new { name = sheet.Name, visibility = "visible" }) },
            warnings = Array.Empty<string>()
        });
}
