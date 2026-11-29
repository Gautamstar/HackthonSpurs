using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

internal static class CandidateWorkbookChecks
{
    /// <summary>Verify unit and heading citations, original cell source, row scope and non-value behavior.</summary>
    internal static async Task RunAsync()
    {
        var id = Guid.NewGuid();
        var fixture = Workbook(id,
            CellRow("Components", 1, "Line", "Input P/N", "Description", "Qty", "UoM", "Unit cost CAD", "Ext cost CAD",
                "Supplier", "Origin", "HS (suggested)")
            .Concat([
                Cell("Components", "A2", "1", "number"), Cell("Components", "B2", "P-17"), Cell("Components", "C2", "Bearing"),
                Cell("Components", "D2", "0", "number"), Cell("Components", "E2", "kit"),
                Cell("Components", "F2", "1.234", "number", "formulaCache"),
                Cell("Components", "G2", "12.3400", "number"), Cell("Components", "H2", "Fictional Components"),
                Cell("Components", "I2", "Canada/Mexico"), Cell("Components", "J2", "7318.15"),
                Cell("Components", "A3", "2", "number"), Cell("Components", "B3", "P-18"), Cell("Components", "D3", "3", "number"),
                Cell("Components", "F3", "1.234", "text"), Cell("Components", "G3", "#N/A", "error"),
                Cell("Components", "A4", "3", "number"), Cell("Components", "B4", "P-19"), Cell("Components", "C4", "TOTAL"),
                Cell("Components", "G4", "500", "number"), Cell("Components", "B5", "NOT-A-ROW"), Cell("Components", "G5", "100", "number")
            ])
            .Concat(CellRow("Mass", 1, "Product", "Line", "Part", "Lot", "Supplier", "Net mass", "Unit"))
            .Concat(CellRow("Mass", 2, "P100", "L01", "P7", "A1", "S1", "0.125", "kg"))
            .Concat(CellRow("Hidden", 1, "Part", "Unit cost CAD"))
            .Concat(CellRow("Hidden", 2, "HIDDEN-1", "99")));
        var result = await CandidateChecks.ProjectAsync(id, fixture);
        var claims = result.Assertions.ToDictionary(assertion => (assertion.Evidence[0].Locator.Sheet, assertion.Evidence[0].Locator.Range));

        Check.Require(claims[("Components", "D2")] is { Field: "quantity", Status: "candidate", NormalizedValue: "0", Unit: "kit" } quantity &&
            quantity.Evidence.Select(evidence => (evidence.Locator.Range, evidence.Excerpt))
            .SequenceEqual([("D2", "0"), ("D1", "Qty"), ("E2", "kit"), ("E1", "UoM")]),
            "Zero and literal unit must retain four distinct native cell citations.");
        Check.Require(claims[("Components", "F2")] is { Field: "unitCost", Status: "candidate", RawValue: "1.234",
            NormalizedValue: "1.234", Unit: "CAD", Evidence: [var amount, var header] } &&
            amount.CellSource == "formulaCache" && header.CellSource == "literal" &&
            header.Excerpt == "Unit cost CAD" && header.Locator.Range == "F1",
            "A stored native number is not ambiguous text; formula cache provenance must remain visible.");
        Check.Require(claims[("Components", "G2")] is { Field: "extendedCost", NormalizedValue: "12.3400", Unit: "CAD" } &&
            claims[("Components", "I2")] is { Field: "declaredOrigin", Status: "unresolved", NormalizedValue: null },
            "Extended cost and plural origin must not be recast as one unit cost or country.");
        Check.Require(claims[("Components", "D3")] is { Status: "unresolved", NormalizedValue: null, Unit: null } &&
            claims[("Components", "F3")] is { Status: "unresolved", NormalizedValue: null, Unit: null } &&
            !claims.ContainsKey(("Components", "G3")), "Missing units, ambiguous text and worksheet errors must not become values.");
        Check.Require(claims[("Mass", "F2")] is { Field: "netMass", NormalizedValue: "0.125", Unit: "kg" } mass &&
            mass.Evidence.Select(evidence => evidence.Locator.Range).SequenceEqual(["F2", "F1", "G2", "G1"]),
            "A single adjacent unit column in a net mass block must retain both source cells.");
        Check.Require(result.Assertions.Count == 18 && result.Assertions.All(assertion =>
            assertion.Evidence.All(evidence => evidence.Locator is { Kind: "cells", Page: null } && evidence.CellSource is not null)),
            "Totals, hidden sheets, headers and post-total values must not produce component values.");

        await CheckSeparatedBlocksAsync(id);
        await CheckMetadataAsync(id);
    }

    /// <summary>Append independently located documentary dates and types, not Excel serials or neighboring row values.</summary>
    private static async Task CheckMetadataAsync(Guid id)
    {
        var legacy = CellRow("Adjacent", 1, "Part", "Origin", null, null, null, null, "Part", "HS code")
            .Concat(CellRow("Adjacent", 2, "LEFT-1", "Canada", null, null, null, null, "RIGHT-1", "7318.15"))
            .Concat(CellRow("Adjacent", 3, "LEFT-2", "Mexico", null, null, null, null, "RIGHT-2", "7326.90")).ToArray();
        var baseline = await CandidateChecks.ProjectAsync(id, Workbook(id, legacy));
        var extra = new[]
        {
            Cell("Adjacent", "C1", "Valid To"), Cell("Adjacent", "D1", "Document Type"), Cell("Adjacent", "E1", "Issue Date"),
            Cell("Adjacent", "C2", "2030-12-31", "date"), Cell("Adjacent", "D2", "Supplier Declaration"),
            Cell("Adjacent", "E2", "2025-01-10"), Cell("Adjacent", "C3", "45892", "number")
        };
        var extended = await CandidateChecks.ProjectAsync(id, Workbook(id, legacy.Concat(extra)));
        Check.Require(JsonSerializer.Serialize(baseline.Assertions) ==
            JsonSerializer.Serialize(extended.Assertions.Take(baseline.Assertions.Count).ToArray()),
            "Metadata headings must not change the legacy payload or interleave with its projection ordinals.");
        var seen = extended.Assertions.Skip(baseline.Assertions.Count).ToArray();
        Check.Require(seen.Select(assertion => (assertion.Field, assertion.NormalizedValue, assertion.Evidence[0].Locator.Range,
            assertion.Evidence[1].Locator.Range)).SequenceEqual([
            ("validTo", "2030-12-31", "C2", "C1"), ("documentType", "supplier_declaration", "D2", "D1"),
            ("documentDate", "2025-01-10", "E2", "E1"), ("validTo", null, "C3", "C1")]),
            "Dates and types need their own stored value and heading; missing cells and numeric serials do not establish validity.");
    }

    /// <summary>Keep neighboring physical tables independent even when each has the same recognized labels.</summary>
    private static async Task CheckSeparatedBlocksAsync(Guid id)
    {
        var fixture = Workbook(id, CellRow("Adjacent", 1, "Part", "Unit Cost", null, "P/N", "Unit Cost", "Currency", "HS", "HS")
            .Concat(CellRow("Adjacent", 2, "LEFT-1", "11.00", null, "RIGHT-1", "22.00", "EUR", "7318.15", "7326.90"))
            .Concat(CellRow("Adjacent", 4, "NOT-IN-TABLE", "99.00", null, "ALSO-NOT-IN-TABLE", "1.23", "USD")));
        var result = await CandidateChecks.ProjectAsync(id, fixture);
        var left = result.Assertions.Single(assertion => assertion.Evidence[0].Locator.Range == "B2");
        var right = result.Assertions.Single(assertion => assertion.Evidence[0].Locator.Range == "E2");
        Check.Require(left is { Status: "unresolved", Unit: null } && left.Evidence.Count == 2 &&
            right is { Status: "candidate", Unit: "EUR" } && right.Evidence.Any(evidence => evidence.Locator.Range == "F2"),
            "A unit column must not be borrowed across a blank column between tables.");
        Check.Require(result.Assertions.Count == 6 && result.Assertions.Where(assertion => assertion.Field == "suggestedHs")
            .Select(assertion => (assertion.NormalizedValue, assertion.Status))
            .SequenceEqual([("7318.15", "conflict"), ("7326.90", "conflict")]),
            "Keep competing HS claims and do not carry a previous heading past a blank row.");
    }

    /// <summary>Build an invented stored native publication with non-value metadata and sheet visibility.</summary>
    private static string Workbook(Guid id, IEnumerable<CellFixture> cells)
    {
        var values = cells.ToArray();
        return JsonSerializer.Serialize(new
        {
            documentId = id,
            version = Wire.Version,
            readerVersion = Wire.WorkbookVersion,
            fragments = values.Select(value => new { method = "native", text = value.Text,
                locator = new { kind = "cells", sheet = value.Sheet, range = value.Address },
                cell = new { kind = value.Kind, source = value.Source } }),
            warnings = Array.Empty<object>(),
            workbook = new { sheets = values.Select(value => value.Sheet).Distinct().Select(name => new
              { name, visibility = name == "Hidden" ? "hidden" : "visible",
                nonValueCells = name == "Components" ? new[] { new { address = "E3", state = "formulaUnavailable" } } : [] }) }
        });
    }

    /// <summary>Enumerate explicit cells from a short synthetic row; null leaves a coordinate unstored.</summary>
    private static IEnumerable<CellFixture> CellRow(string sheet, int row, params string?[] values) =>
        values.Select((text, index) => text is null ? null : Cell(sheet, $"{(char)('A' + index)}{row}", text)).OfType<CellFixture>();

    /// <summary>Provide one independently stored synthetic scalar with its exact worksheet location.</summary>
    private static CellFixture Cell(string sheet, string address, string text, string kind = "text", string source = "literal") =>
        new(sheet, address, text, kind, source);

    private sealed record CellFixture(string Sheet, string Address, string Text, string Kind, string Source);
}
