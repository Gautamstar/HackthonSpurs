using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Reject unit, authority and missingness attribution across independent CSV header segments.</summary>
internal static class CsvObservationBandsChecks
{
    /// <summary>Falsify extraction across blank separators, after unresolved anchors and amid contradictory local measurements.</summary>
    internal static void Run()
    {
        UnanchoredNeighbor();
        IndependentTables();
        TableBoundary();
        AmbiguousAdjacentAnchors();
    }

    /// <summary>Keep the table active when one unsupported identifier precedes a valid data row.</summary>
    private static void UnanchoredNeighbor()
    {
        var result = Project([
            ["Part", "Qty", "", "Unit", "Supplier"],
            ["UNRESOLVED, IDENT", "3", "", "lb", "Different supplier"],
            ["SYN-QA-CSV", "2", "", "kg", "Separate vendor block"]
        ]);
        var header = result.Rows.Single(row => row.Locator.Row == 1);
        Check.Require(header.Fields.Any(field => field is { Literal: "", Field: ObservationWire.SourceText,
            Evidence: [{ Locator.Column: 3 }] }), "An explicit blank heading must remain located.");
        var first = result.Rows.Single(row => row.RowKey == "csvCell/2/1");
        var next = result.Rows.Single(row => row.RowKey == "csvCell/3/1");
        var neighbor = result.Rows.Single(row => row.RowKey == "csvCell/3/4");
        Check.Require(first.Fields.Single(field => field.Field == CandidateFields.PartId).Status == CandidateLexicon.Unresolved &&
            next.Fields.Any(field => field is { Field: CandidateFields.PartId, Normalized: "SYN-QA-CSV",
                Evidence: [{ Locator: { Row: 3, Column: 1 } }, { Locator: { Row: 1, Column: 1 } }] }) &&
            next.Fields.Single(field => field.Field == CandidateFields.Quantity) is { Literal: "2", Unit: null } &&
            next.Fields.All(field => field.Evidence.All(e => e.Locator.Column <= 2)) &&
            neighbor.Fields.Select(field => (field.Field, field.Literal))
                .SequenceEqual([(ObservationWire.SourceText, "kg"), (ObservationWire.SourceText, "Separate vendor block")]),
            "An incomplete row may not reset the header, and an unanchored neighbor cannot supply units or supplier.");
    }

    /// <summary>Normalize only group-local currencies and keep conflicting countries and units inside their actual source block.</summary>
    private static void IndependentTables()
    {
        string?[][] data = [
            ["Article", "Quantité", "Unité", "Unité", "Origine", "Origine", "Coût étendu", "Devise", "",
                "Article", "Quantité", "Unité", "Origine", "Coût étendu", "Devise"],
            ["PART-A", "2", "kg", "lb", "Mexique", "Canada", "12", "CAD", "",
                "PART-B", "3", "kg", "Chine", "33", "USD", "extra"]
        ];
        var result = Project(data);
        var left = result.Rows.Single(row => row.RowKey == "csvCell/2/1");
        var right = result.Rows.Single(row => row.RowKey == "csvCell/2/10");
        var countries = left.Fields.Where(field => field.Field == CandidateFields.DeclaredOrigin).ToArray();
        Check.Require(left.Fields.Single(field => field.Field == CandidateFields.PartId).Normalized == "PART-A" &&
            right.Fields.Single(field => field.Field == CandidateFields.PartId).Normalized == "PART-B" &&
            left.Fields.Single(field => field.Field == CandidateFields.Quantity) is
                { Unit: null, Normalized: null, Status: CandidateLexicon.Unresolved } &&
            right.Fields.Single(field => field.Field == CandidateFields.Quantity) is { Unit: "kg", Normalized: "3" } &&
            left.Fields.Single(field => field.Field == CandidateFields.ExtendedCost) is { Unit: "CAD", Normalized: "12" } &&
            right.Fields.Single(field => field.Field == CandidateFields.ExtendedCost) is { Unit: "USD", Normalized: "33" } &&
            countries.Select(field => (field.Normalized, field.Status))
                .SequenceEqual([("MX", CandidateLexicon.Conflict), ("CA", CandidateLexicon.Conflict)]) &&
            right.Fields.Single(field => field.Field == CandidateFields.DeclaredOrigin) is
                { Normalized: "CN", Status: CandidateLexicon.Candidate } &&
            result.Rows.Single(row => row.RowKey == "csvCell/2/16").Fields is
                [{ Field: ObservationWire.SourceText, Literal: "extra" }],
            "Independent CSV blocks may not merge IDs, use another currency, or share conflict state.");
    }

    /// <summary>Discontinue a known header only at a blank separator or replacement and never invent a missing field for a neighboring band.</summary>
    private static void TableBoundary()
    {
        var result = Project([
            ["Part", "Qty", "", "Unit"],
            ["PART-A", null, "", "kg"],
            ["", "", "", ""],
            ["ORPHAN", "9", "", "kg"],
            ["Part", "Origin"],
            ["PART-B", "Chine"]
        ]);
        var sparse = result.Rows.Single(row => row.RowKey == "csvCell/2/1");
        Check.Require(sparse.Fields.Single(field => field.Field == CandidateFields.Quantity) is
                { Literal: null, Status: ObservationWire.Missing, Evidence: [{ Locator.Row: 1 }] } &&
            result.Rows.Single(row => row.Locator.Row == 3).Fields.All(f => f is { Field: ObservationWire.SourceText, Literal: "" }) &&
            result.Rows.Single(row => row.Locator.Row == 4).Fields.All(f => f.Field == ObservationWire.SourceText) &&
            result.Rows.Single(row => row.Locator.Row == 6).Fields.Single(f => f.Field == CandidateFields.DeclaredOrigin) is
                { Normalized: "CN", Evidence: [{ Locator.Row: 6 }, { Locator.Row: 5 }] },
            "An explicit blank record ends attribution; absent sparse data and genuine empty cells stay distinct.");
    }

    /// <summary>Repeated anchor labels without a physical boundary cannot be paired by guessing another table.</summary>
    private static void AmbiguousAdjacentAnchors()
    {
        var result = Project([
            ["Part", "Qty", "Unit", "Part", "Qty", "Unit"],
            ["PART-A", "2", "kg", "PART-B", "3", "kg"]
        ]);
        Check.Require(result.Issues.Contains(ObservationWire.MixedHeader) &&
            result.Rows.Single(row => row.Locator.Row == 2).Fields.All(field => field.Field == ObservationWire.SourceText),
            "Adjacent repeated anchors must not pair quantities and units with a guessed identity.");
    }

    /// <summary>Build one synthetic native publication at exact record/column coordinates; null means an absent fragment.</summary>
    private static ObservationProjection Project(string?[][] matrix)
    {
        var id = Guid.NewGuid();
        var cells = matrix.SelectMany((row, r) => row.Select((text, c) =>
            (text, locator: new { kind = Wire.CsvCell, row = r + 1, column = c + 1 }))).ToArray();
        return DocumentObservationParser.Project(id, JsonSerializer.Serialize(new
        {
            documentId = id, version = Wire.Version, readerVersion = Wire.CsvVersion,
            fragments = cells.Where(cell => cell.text is { Length: > 0 }).Select(cell => new
            {
                method = Wire.Native, cell.locator, cell.text
            }),
            warnings = Array.Empty<object>(),
            csv = new { rowCount = matrix.Length, blankCells = cells.Where(cell => cell.text == "").Select(cell => cell.locator) }
        }), CancellationToken.None);
    }
}
