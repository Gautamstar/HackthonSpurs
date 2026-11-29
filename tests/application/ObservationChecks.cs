using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

internal static class ObservationChecks
{
    /// <summary>Check wrong-document refusal, missing and hidden evidence, and physical row attribution on native readings.</summary>
    internal static void Run()
    {
        var id = Guid.NewGuid();
        var data = Cells(id, [
            (1, "A", "Ligne"), (1, "B", "Référence"), (1, "C", "Quantité"),
            (1, "D", "Unité"), (1, "E", "Coût étendu"), (1, "F", "Devise"),
            (2, "A", "10"), (2, "B", "CAP-01"), (2, "C", "3"), (2, "D", "EA"),
            (2, "E", "3,50"), (3, "A", "Ligne"), (3, "B", "Référence"),
            (3, "C", "Quantité"), (3, "D", "Unité"), (4, "B", "CAP-04")]);
        var projection = DocumentObservationParser.Project(id, data, default);
        var one = projection.Rows.Single(r => r.Locator.Row == 2);
        var two = projection.Rows.Single(r => r.Locator.Row == 4);
        var cost = one.Fields.Single(f => f.Field == "extendedCost");
        var missing = two.Fields.Single(f => f.Field == "quantity");
        Check.Require(projection.Outcome == "partial" && projection.Issues.Contains("hidden_sheet_not_read") &&
            one.Kind == "material" && two.Kind == "material" && one.RowKey != two.RowKey,
            "Hidden worksheets and incomplete rows cannot yield a complete document.");
        Check.Require(cost.Literal == "3,50" && cost.Normalized == null && cost.Evidence[0].Locator.Range == "E2" &&
            missing.Literal == null && missing.Status == "missing" && missing.Evidence.Single().Locator.Range == "C3",
            "Cost without a currency stays literal and missing cells stay missing under the correct header.");
        Check.Require(DocumentObservationParser.Project(Guid.NewGuid(), data, default).Outcome == "unavailable" &&
            DocumentObservationParser.Project(id, "{}", default).Outcome == "unavailable",
            "A malformed or mismatched publication must not publish a row.");
        var duplicate = Cells(id, [(1, "A", "Part"), (1, "B", "Line"), (1, "C", "Part"), (2, "A", "CAP-1"), (2, "C", "CAP-2")]);
        var reject = DocumentObservationParser.Project(id, duplicate, default);
        Check.Require(reject.Rows.All(r => r.Kind != "material" && r.Kind != "declaration") &&
            reject.Rows.Any(r => r.Issues.Contains("ambiguous_columns")),
            "Adjacent repeated headings cannot silently form one business record.");
        var bands = DocumentObservationParser.Project(id, Cells(id, [(1, "A", "Part"), (1, "B", "Qty"),
            (1, "D", "Unit"), (1, "E", "Supplier"), (2, "A", "CAP-1"), (2, "B", "2"),
            (2, "D", "kg"), (2, "E", "Separate vendor")]), default).Rows.Where(r => r.Locator.Row == 2).ToArray();
        var material = bands.Single(r => r.Kind == "material");
        Check.Require(bands.Length == 2 && material.Fields.All(f => f.Field != "supplier") &&
            material.Fields.Single(f => f.Field == "quantity") is { Literal: "2", Unit: null, Normalized: null } &&
            bands.Single(r => r != material).Fields.Any(f => f.Field == "supplier" && f.Literal == "Separate vendor"),
            "A blank header column divides two row groups; the material cannot borrow a vendor or quantity unit.");
    }

    /// <summary>Build a bounded synthetic reading from explicit physical coordinates for the expected receipt.</summary>
    private static string Cells(Guid id, (int Row, string Col, string Value)[] cells) =>
        JsonSerializer.Serialize(new
        {
            documentId = id, version = Wire.Version, readerVersion = Wire.WorkbookVersion, warnings = Array.Empty<object>(),
            fragments = cells.Select(c => new { method = "native", text = c.Value,
                cell = new { kind = "text", source = "literal" }, locator = new { kind = "cells", sheet = "Sheet", range = c.Col + c.Row } }),
            workbook = new { sheets = new[] { new { name = "Sheet", visibility = "visible" }, new { name = "Internal", visibility = "hidden" } } }
        });
}
