using System.Globalization;
using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Prove that strict native table families produce located provisional records, not inferred classifications or authority.</summary>
internal static class NativeTabularSchemaChecks
{
    /// <summary>Exercise independently authored manufacturing, master data and register examples and rejection cases.</summary>
    internal static void Run()
    {
        CsvManufacturing();
        CsvMasterData();
        WorkbookRegisters();
    }

    /// <summary>Keep each component scope explicit and refuse to attribute undocumented currency or an orphan row.</summary>
    private static void CsvManufacturing()
    {
        string?[][] data = [
            ["parent_item", "parent_rev", "seq", "component_item", "component_desc", "qty_per", "uom",
                "std_cost", "ext_std_cost", "vendor_code", "currency"],
            ["SYN-ASSEMBLY", "A", "1", "SYN-BRACKET", "Bracket stock", "2", "kg", "5.40", "10.80", "SYN-SUPPLIER", "CAD"],
            ["OTHER-PARENT", "B", "1", "OTHER-COMPONENT", "Second exact line", "3", "ea", "6.20", "18.60", "OTHER-SUPPLIER", ""],
            ["TOTAL", null, null, null, "", "", "", "", "", "", ""],
            ["ORPHAN", "A", "1", "UNSCOPED", "Not attributed", "5", "ea", "9.00", "", "", "CAD"]
        ];
        var result = Csv(data);
        var first = result.Rows.Single(row => row.RowKey == "csvCell/2");
        var second = result.Rows.Single(row => row.RowKey == "csvCell/3");
        Check.Require(result.Rows.Count(row => row.Kind == ObservationWire.Material) == 2 &&
            first.ScopeKey is null && second.ScopeKey is null &&
            first.Fields.Any(f => f is { Field: CandidateFields.PartId, Normalized: "SYN-BRACKET",
                Evidence: [{ Locator: { Row: 2, Column: 4 } }, { Locator: { Row: 1, Column: 4 } }] }) &&
            first.Fields.Any(f => f is { Field: CandidateFields.Quantity, Normalized: "2", Unit: "kg",
                Evidence: [{ Locator.Column: 6 }, { Locator.Column: 6 }, { Locator.Column: 7 }, { Locator.Column: 7 }] }) &&
            first.Fields.Any(f => f is { Field: CandidateFields.ExtendedCost, Normalized: "10.80", Unit: "CAD" }) &&
            second.Fields.Any(f => f is { Field: CandidateFields.ExtendedCost, Literal: "18.60", Unit: null, Normalized: null }) &&
            second.Fields.Any(f => f is { Field: CandidateFields.ProductId, Normalized: "OTHER-PARENT" }) &&
            !result.Rows.SelectMany(row => row.Fields).Any(f => f.Field == CandidateFields.DeclaredOrigin),
            "ERP-like rows must independently cite component, parent, quantity and same-row units without inventing commercial scopes.");
        Check.Require(result.Rows.Single(row => row.RowKey == "csvCell/5").Fields.All(f => f.Field == ObservationWire.SourceText),
            "A non-identity row ends the recognized block rather than inheriting its header into further records.");

        data[0][4] = "component_item";
        var duplicate = Csv(data);
        Check.Require(!duplicate.Rows.Any(row => row.Kind == ObservationWire.Material),
            "A duplicate component heading is ambiguous even when its printed values appear plausible.");
    }

    /// <summary>Map a supplier or customer directory without assigning an address to a material or an origin claim.</summary>
    private static void CsvMasterData()
    {
        var vendor = Csv([
            ["vendor_id", "vendor_code", "vendor_name", "address1", "country", "status", "currency"],
            ["77", "SYN-V", "Invented Components", "100 Sample Street", "Canada", "Active", "EUR"]
        ]).Rows.Single(row => row.RowKey == "csvCell/2");
        Check.Require(vendor.Kind == ObservationWire.SourceRow && vendor.ScopeKey is null &&
            vendor.Fields.Any(f => f is { Field: CandidateFields.SupplierId, Normalized: "SYN-V" }) &&
            vendor.Fields.Any(f => f is { Field: CandidateFields.Supplier, Normalized: "Invented Components" }) &&
            vendor.Fields.Any(f => f is { Field: ObservationWire.SourceText, Literal: "Canada" }) &&
            vendor.Fields.All(f => f.Field != CandidateFields.DeclaredOrigin && f.Field != CandidateFields.ManufacturingOrigin),
            "A vendor directory entry and address must never turn into a part or a country of origin.");

        var customers = Csv([
            ["cust_id", "cust_code", "name", "address1", "country", "status"],
            ["101", "SYN-CUST", "Invented Workshop", "7 Sample Road", "France", "Review"]
        ]);
        Check.Require(customers.Outcome == ObservationWire.Partial && customers.Rows.Any(row =>
            row.Fields.Any(f => f is { Field: TabularSchemas.CustomerIdentity, Normalized: "SYN-CUST" }) &&
            row.Fields.Any(f => f is { Field: TabularSchemas.CustomerName, Normalized: "Invented Workshop" }) &&
            row.Fields.All(f => f.Field != CandidateFields.Supplier)),
            "Read an explicit customer register, not a supplier or origin proof.");
    }

    /// <summary>Check invoice-ledger currencies and prevent directory rows from carrying approvals or crossing physical gaps.</summary>
    private static void WorkbookRegisters()
    {
        var invoice = Book([
            ["Vendor", "Vendor name", "Invoice no.", "Invoice date", "Cur", "Total", "Total CAD", "Status"],
            ["SYN-REG", "Invented Components", "SYN-I-001", "2026-11-28", "USD", 70.25m, 92.20m, "Paid"],
            [],
            ["AFTER-GAP", "Not in same register", "NONE", "2026-11-28", "USD", 21m, 25m, "Paid"]
        ]);
        var row = invoice.Rows.Single(r => r.Locator.Row == 2);
        Check.Require(invoice.Outcome == ObservationWire.Partial &&
            row is { Kind: ObservationWire.SourceRow, ScopeKey: null } &&
            row.Fields.Any(f => f is { Field: CandidateFields.InvoiceNumber, Normalized: "SYN-I-001",
                Evidence: [{ Locator.Range: "C2" }, { Locator.Range: "C1" }] }) &&
            row.Fields.Any(f => f is { Field: TabularSchemas.InvoiceTotal, Unit: "USD", Normalized: "70.25",
                Evidence: [{ Locator.Range: "F2" }, { Locator.Range: "F1" }, { Locator.Range: "E2" }, { Locator.Range: "E1" }] }) &&
            row.Fields.Any(f => f is { Field: TabularSchemas.InvoiceTotalCad, Unit: "CAD", Normalized: "92.20",
                Evidence: [{ Locator.Range: "G2" }, { Locator.Range: "G1" }] }) &&
            row.Fields.All(f => f.Field != CandidateFields.ExtendedCost) &&
            invoice.Rows.Single(r => r.Locator.Row == 4).Fields.All(f => f.Field == ObservationWire.SourceText),
            "Keep the two reported totals distinct from material cost, and cite the actual ledger cells only.");

        var suppliers = Book([
            ["Code", "Supplier", "Commodity", "Basis of approval", "Status", "Cert no.", "Cert expiry"],
            ["SYN-REG", "Invented Components", "Stock", "Self-reported", "Approved", "SYN-CERT", "2026-11-29"]
        ]);
        Check.Require(suppliers.Rows.Last() is { Kind: ObservationWire.SourceRow, ScopeKey: null } supplier &&
            supplier.Fields.Any(f => f is { Field: CandidateFields.Supplier, Normalized: "Invented Components" }) &&
            supplier.Fields.Any(f => f is { Field: ObservationWire.SourceText, Literal: "SYN-CERT" }) &&
            supplier.Fields.All(f => f.Field != CandidateFields.DocumentType && f.Field != CandidateFields.ValidTo),
            "Supplier register cells are observed supplier data, never an approved or extracted certificate.");
    }

    /// <summary>Construct a native CSV result with declared row count and physical blank coordinates for the supplied matrix.</summary>
    private static ObservationProjection Csv(string?[][] cells)
    {
        var id = Guid.NewGuid();
        var located = cells.SelectMany((r, ri) => r.Select((text, ci) =>
            (text, locator: new { kind = Wire.CsvCell, row = ri + 1, column = ci + 1 }))).ToArray();
        return DocumentObservationParser.Project(id, JsonSerializer.Serialize(new
        {
            documentId = id, version = Wire.Version, readerVersion = Wire.CsvVersion,
            fragments = located.Where(c => c.text is { Length: > 0 }).Select(c => new { c.text, c.locator, method = Wire.Native }),
            warnings = Array.Empty<object>(),
            csv = new { rowCount = cells.Length, blankCells = located.Where(c => c.text == "").Select(c => c.locator) }
        }), default);
    }

    /// <summary>Construct a visible workbook result with independently located test values from each supplied cell.</summary>
    private static ObservationProjection Book(object[][] cells)
    {
        var id = Guid.NewGuid();
        const string sheet = "Invented register";
        var fragments = cells.SelectMany((r, ri) => r.Select((value, ci) => new
        {
            method = Wire.Native, text = Convert.ToString(value, CultureInfo.InvariantCulture),
            locator = new { kind = Wire.Cells, sheet, range = $"{(char)('A' + ci)}{ri + 1}" },
            cell = new { source = WorkbookFormat.Literal, kind = value is string ? WorkbookFormat.Text : WorkbookFormat.Number }
        }));
        return DocumentObservationParser.Project(id, JsonSerializer.Serialize(new
        {
            documentId = id, version = Wire.Version, readerVersion = Wire.WorkbookVersion, fragments,
            warnings = Array.Empty<object>(),
            workbook = new { sheets = new[] { new { name = sheet, visibility = WorkbookFormat.Visible, nonValueCells = Array.Empty<object>() } } }
        }), default);
    }
}
