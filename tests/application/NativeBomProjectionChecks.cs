using System.Text.Json;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

internal static class NativeBomProjectionChecks
{
    private const string Product = "SC-TRIAL-7";
    private const string Costing = "Synthetic costing";

    /// <summary>Verify exact source scopes, physically independent rows and unknown cost/revision behavior.</summary>
    internal static async Task RunAsync()
    {
        var bomId = Guid.NewGuid();
        var costingId = Guid.NewGuid();
        var sources = new ProductProofPublications();
        sources.Publications.Add(bomId, Bom(bomId));
        sources.Publications.Add(costingId, Cost(costingId));
        var queries = new NativeBomProjection(sources);

        var scope = (await queries.DiscoverAsync(bomId, default)).Value!.Single();
        Check.Require(scope is { ProductKey: Product, Revision: "C", Status: "Released", DrawingId: "DRAW-7" } &&
            scope.Source.Cells.SequenceEqual(["A1", "A2"]), "The selected native BOM must cite the printed product and revision.");
        var detail = (await queries.ProjectAsync(Product, "C", bomId, costingId, default)).Value!;
        Check.Require(detail is { BomInputsComplete: true, Inputs.Count: 3, CostCompatibility: "revision_unconfirmed",
            FinishedUnitCost: { Amount: 87.25m, Currency: "CAD", Basis: "standard_cost_per_finished_unit" } },
            "Standard finished cost with no source revision remains distinct from usable revision-specific material costs.");
        Check.Require(detail.FinishedUnitCost!.Source is { DocumentId: var doc, Sheet: Costing } && doc == costingId &&
            detail.FinishedUnitCost.Source.Cells.SequenceEqual(["D5", "D4", "A2", "A5", "A4", "A1"]),
            "Finished standard cost must cite its own product, amount, heading, and basis, not the BOM receipt.");
        Check.Require(detail.Inputs[0] is { Row: 5, HeaderRow: 4, Block: 1, LineId: "10", PartId: "PN-1",
            Quantity: 2m, Unit: "ea", Supplier: "Sample Supplies", LotId: "L-1", SupplierId: "S-1",
            ExtendedCost: { Amount: 10m, Currency: "CAD", Basis: "material_per_finished_unit" },
            UnitCost: { Amount: 5m, Currency: "CAD", Basis: "per_input_unit" } } first &&
            first.ExtendedCost!.Source.Cells.SequenceEqual(["G5", "G4", "A10"]) &&
            first.UnitCost!.Source.Cells.SequenceEqual(["F5", "F4", "E5", "E4"]),
            "BOM amounts must preserve independent printed amounts and physical cell citations for both bases.");
        Check.Require(detail.Inputs[1] is { Row: 6, PartId: "PN-2", ExtendedCost: null, UnitCost: null } &&
            detail.Inputs[2] is { Row: 7, PartId: "PN-3", Quantity: 0m, ExtendedCost: { Amount: 0m } } &&
            detail.Issues.Contains("bom_input_cost_unavailable"), "Empty, inexact, cached, and literal zero amounts have different effects.");
        Check.Require(detail.Inputs[0].SuggestedHs is { Value: "7318.15.90" } hint &&
            hint.Source.Cells.SequenceEqual(["K5", "K4"]) && detail.Inputs[1].SuggestedHs is null,
            "Only the input with a code carries the exact printed HS suggestion and its heading, without truncation or borrowing.");

        var wrong = (await queries.ProjectAsync(Product, "B", bomId, costingId, default)).Value!;
        Check.Require(wrong is { BomInputsComplete: false, BomRevision: null, Inputs.Count: 0 } &&
            wrong.Issues.Contains("bom_scope_unconfirmed"),
            "A different requested revision must not silently substitute a released revision for the selected product.");

        await ValidateIncompatibleSourcesAsync(queries, sources, bomId, costingId);
        await ValidatePrintedBasisAsync(sources, bomId, costingId);
        await ValidateReviewAnchoringAsync(bomId);
    }

    /// <summary>Keep native transcriptions scoped when issue, ambiguity, revision, or source locators disagree.</summary>
    private static async Task ValidateIncompatibleSourcesAsync(NativeBomProjection queries, ProductProofPublications sources,
        Guid bomId, Guid costingId)
    {
        foreach (var (revision, expected) in new[] { ("B", "revision_mismatch"), ("C", "revision_matched") })
        {
            sources.Publications[costingId] = Cost(costingId, revision);
            var result = (await queries.ProjectAsync(Product, "C", bomId, costingId, default)).Value!;
            Check.Require(result is { FinishedUnitCost.Basis: "standard_cost_per_finished_unit" } &&
                result.CostCompatibility == expected && result.FinishedUnitCost!.Source.Cells.Contains("E5"),
                "An explicit costing revision remains separable from the reported cost basis, even when it matches.");
        }

        sources.Publications[costingId] = Cost(costingId, duplicate: true);
        Check.Require((await queries.ProjectAsync(Product, "C", bomId, costingId, default)).Value is
            { CostCompatibility: "unavailable", FinishedUnitCost: null },
            "Ambiguous duplicate costs must not choose an amount by workbook order.");
        sources.Publications[bomId] = Bom(bomId, note: "Costs in CAD per unit. All costs USD per unit.");
        Check.Require((await queries.ProjectAsync(Product, "C", bomId, null, default)).Value is { Inputs.Count: 3 } unknown &&
            unknown.Inputs.All(input => input.ExtendedCost is null),
            "Conflicting finished-unit bases must not supply line amounts or drop rows.");
        sources.Publications[bomId] = Bom(bomId, metadata: "Drawing DRAW-7 Rev C | Status: Draft | Status: Released");
        Check.Require((await queries.DiscoverAsync(bomId, default)).Value is { Count: 0 },
            "Contradictory worksheet statuses cannot be resolved to released.");
        sources.Publications[bomId] = Bom(bomId, hsHeading: "HS");
        Check.Require((await queries.ProjectAsync(Product, "C", bomId, null, default)).Value!.Inputs[0].SuggestedHs is null,
            "A generic classification column may be separately reviewed, but must not be relabeled as a suggested input code.");
        sources.Publications[bomId] = Bom(bomId, afterTotal: true);
        Check.Require((await queries.ProjectAsync(Product, "C", bomId, null, default)).Value is
            { Inputs.Count: 3, BomInputsComplete: false } partial && partial.Issues.Contains("bom_inputs_incomplete"),
            "Possible inputs after a total cannot be assigned to the scoped table or treated as complete.");
        sources.Publications[bomId] = Bom(bomId, missingFormulaRow: true);
        Check.Require((await queries.ProjectAsync(Product, "C", bomId, null, default)).Value is
            { Inputs.Count: 3, BomInputsComplete: false } formula && formula.Inputs[2] is
            { Row: 7, PartId: null, LineId: null, ExtendedCost: null } && formula.Inputs[2].Source.Cells.SequenceEqual(["G7"]),
            "Even an input with only an explicit unavailable formula remains located, without providing a complete basis.");
        sources.Publications[bomId] = Bom(Guid.NewGuid());
        Check.Require((await queries.DiscoverAsync(bomId, default)).Value is { Count: 0 } &&
            (await queries.DiscoverAsync(Guid.NewGuid(), default)).Error == Errors.DocumentNotFound,
            "Receipt mismatches and missing receipts must not read another workbook.");
    }

    /// <summary>Keep a physically identified printed date distinct from missing monetary values and optional costing.</summary>
    private static async Task ValidatePrintedBasisAsync(ProductProofPublications sources, Guid bomId, Guid costingId)
    {
        var ledger = new ProductProofTestLedger();
        var proof = new ProductLineQueries(ledger,
            new ProductReviewRows(new ReviewSources(new ExtractEvidenceCandidates(sources)), sources), TimeProvider.System);
        var tracker = new PrivateValueTrackerQueries(new NativeBomProjection(sources), ledger, proof, TimeProvider.System,
            TrackerObservationFixture.None);
        var selection = new TrackerSelection(Product, "C", bomId, costingId);
        sources.Publications[costingId] = Cost(costingId, "C");
        sources.Publications[bomId] = Bom(bomId, datedNotes: [null, "Cost basis date: 2030-04-09"]);
        var separated = (await tracker.ReadAsync(selection, default)).Value!;
        Check.Require(separated is { DenominatorComplete: false, CostBasisDate: { Date: var date, Source: var citation } } &&
            date == new DateOnly(2030, 4, 9) && citation.DocumentId == bomId && citation.Cells.SequenceEqual(["A12"]),
            "A printed date separated by a visually blank row remains cited for an incomplete, independently selected BOM.");
        foreach (string?[] notes in new[] { new[] { "Cost basis date: 2030-04-09", "Cost basis date: 2030-05-10" },
            new[] { "Unrelated footer", "Cost basis date: 2030-04-09" }, new[] { "Cost basis date: not a date" } })
        {
            sources.Publications[bomId] = Bom(bomId, datedNotes: notes);
            Check.Require((await tracker.ReadAsync(selection, default)).Value is { CostBasisDate: null, KnownValue: 10m },
                "Contradictory, disconnected or invalid date text must not change native amounts or be replaced with an evaluation date.");
        }
    }

    /// <summary>Prove that title-derived proposals are additive, physically grouped and usable only through real reviewed baseline creation.</summary>
    private static async Task ValidateReviewAnchoringAsync(Guid receipt)
    {
        var normal = Bom(receipt);
        var draft = Bom(receipt, metadata: "Drawing DRAW-7 Rev C | Status: Draft");
        var prior = await CandidateChecks.ProjectAsync(receipt, draft);
        var current = await CandidateChecks.ProjectAsync(receipt, normal);
        Check.Require(current.Assertions.Count == prior.Assertions.Count + 3 &&
            JsonSerializer.Serialize(prior.Assertions) == JsonSerializer.Serialize(current.Assertions.Take(prior.Assertions.Count).ToArray()),
            "A scoped title extension must preserve every legacy assertion payload and ordinal.");

        var documents = new ProductProofPublications();
        await documents.ApproveAsync(receipt, normal);
        var reader = new ReviewSources(new ExtractEvidenceCandidates(documents));
        var reviews = new CandidateReviewQueries(reader, documents);
        var list = (await reviews.ListAsync(receipt, 0, 50, default)).Value!;
        var row = list.Items.Where(item => item.WorkbookRow is { Row: 5, HeaderRow: 4, FirstColumn: 1 }).ToArray();
        Check.Require(row.Single(item => item.Source.Field == "productId").Source is
            { NormalizedValue: Product, Evidence: [var title, var line, var part] } &&
            title.Locator.Range == "A1" && title.Excerpt == Product + " Invented bracket - Engineering BOM" &&
            line.Locator.Range == "A5" && part.Locator.Range == "B5",
            "Product context must cite the literal actual title and exact physical line/part, not fabricate a Product cell.");

        var ledger = new ProductProofTestLedger();
        var create = new CreateProductLine(new ProductReviewRows(reader, documents), ledger, TimeProvider.System);
        var ids = row.Where(item => item.Source.Field is "productId" or "lineId" or "partId" or "lotId" or "supplierId")
            .Select(item => new ProductAssertionRef(item.AssertionId, 1)).ToArray();
        var result = await create.ExecuteAsync(new(Guid.NewGuid(), "Reviewed synthetic BOM evidence.", null, null,
            new(receipt, ids)), ProductProofPublications.Actor, default);
        Check.Require(result.Value is { Location: { Sheet: Product, Row: 5, HeaderRow: 4, FirstColumn: 1 },
            Identity: { ProductId: Product, LineId: "10", PartId: "PN-1", LotId: "L-1", SupplierId: "S-1" } },
            "The existing review-to-baseline workflow must accept the same physically cited tracker row with no Product column.");
    }

    /// <summary>Build invented native BOM cells, including missing and stale exact amounts and a separate footer.</summary>
    private static string Bom(Guid id, string metadata = "Drawing DRAW-7 Rev C | Status: Released",
        string note = "Costs in CAD per unit.", bool afterTotal = false, bool missingFormulaRow = false, string hsHeading = "HS (suggested)", IReadOnlyList<string?>? datedNotes = null)
    {
        var cells = Row(1, Product + " Invented bracket - Engineering BOM")
            .Concat(Row(2, metadata))
            .Concat(Row(4, "Line", "Input P/N", "Description", "Qty", "UoM", "Unit cost CAD", "Ext cost CAD",
                "Supplier", "Lot", "Supplier ID", hsHeading))
            .Concat(Row(5, "10", "PN-1", "Machined spacer", 2, "ea", 5, 10, "Sample Supplies", "L-1", "S-1", "7318.15.90"))
            .Concat(Row(6, "20", "PN-2", "Second spacer", 2, "ea", null, null))
            .Concat([new Cell("F6", "1e-900", "number"), new Cell("G6", "0", "number", "formulaCache")])
            .Concat(missingFormulaRow ? [] : Row(7, "30", "PN-3", "Zero line", 0, "ea", 0, 0))
            .Concat(Row(8, null, null, "Total material cost", null, null, null, 10))
            .Concat(afterTotal ? Row(9, "99", "PN-99") : [])
            .Concat(Row(10, note)).Concat((datedNotes ?? []).SelectMany((text, index) => Row(11 + index, text)));
        return Workbook(id, Product, cells, missingFormulaRow ? ["G7"] : []);
    }

    /// <summary>Build a costing receipt with no inferred revision and an optional independently stated revision or duplicate row.</summary>
    private static string Cost(Guid id, string? revision = null, bool duplicate = false)
    {
        var cells = Row(1, "Synthetic - Standard Costing 2026")
            .Concat(Row(2, "Prepared locally. All costs CAD per unit."))
            .Concat(Row(4, "Part no.", "Material CAD", "Conversion CAD", "Unit cost CAD", revision is null ? null : "Revision"))
            .Concat(Row(5, Product, 10m, 77.25m, 87.25m, revision))
            .Concat(duplicate ? Row(6, Product, 10m, 90m, 100m, revision) : []);
        return Workbook(id, Costing, cells);
    }

    /// <summary>Serialize an independently located invented result with the same public native reading contract.</summary>
    private static string Workbook(Guid id, string sheet, IEnumerable<Cell> cells, string[]? unavailable = null) => JsonSerializer.Serialize(new
    {
        documentId = id, version = Wire.Version, readerVersion = Wire.WorkbookVersion,
        fragments = cells.Select(value => new
        {
            method = "native", text = value.Text, locator = new { kind = "cells", sheet, range = value.Address },
            cell = new { kind = value.Kind, source = value.Source }
        }),
        workbook = new { sheets = new[] { new { name = sheet, visibility = "visible",
            nonValueCells = (unavailable ?? []).Select(address => new { address, state = "formulaUnavailable" }) } } }
    });

    /// <summary>Map sparse invented row values to typed native cell locations.</summary>
    private static IEnumerable<Cell> Row(int row, params object?[] values) => values
        .Select((value, i) => value is null ? null : new Cell($"{(char)('A' + i)}{row}",
            FormattableString.Invariant($"{value}"), value is string ? "text" : "number")).OfType<Cell>();

    private sealed record Cell(string Address, string Text, string Kind, string Source = "literal");
}
