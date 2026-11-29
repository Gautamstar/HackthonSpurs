using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Use invented saved publications to verify printed BOM row extraction without OCR or original storage.</summary>
internal static class PrintedBomChecks
{
    private const string Title = "BILL OF MATERIALS";
    private const string Section = "BOM Details";
    private static readonly Component[] Components =
    [
        new("TEST-FACE-01", "Mounting face", "4.20", "kg", "Sample Forge"),
        new("TEST-AXLE-02", "Keyed axle", "2", "ea", "Demo Alloy"),
        new("TEST-SHIM-03", "Adjustment shim", "6", "ea", "Practice Foundry"),
        new("TEST-CAP-KIT", "End cap", "1", "kit", "Fixture Parts"),
        new("TEST-PLUG-05", "Expansion plug", "3", "ea", "Demo Alloy"),
        new("TEST-WIRE-06", "Lock wire", "0.25", "kg", "Sample Forge"),
        new("TEST-SPRING-07", "Travel spring", "8", "ea", "Practice Foundry"),
        new("TEST-PASTE-08", "Assembly paste", "0.60", "kg", "Fixture Parts"),
        new("TEST-ROD-09", "Locator rod", "2.75", "kg", "Training Works")
    ];

    /// <summary>Check nine visual records, an explicit SPUR transcript table, and the refusal to borrow nearby text.</summary>
    internal static void Run()
    {
        var id = Guid.NewGuid();
        var scan = Project(id, Wire.LocalPdfVersion, Scan());
        var expected = Components.ToArray();
        expected[1] = expected[1] with { Description = "Keyed axle size XL" };
        CheckComponents(scan, expected, visual: true);
        var wrapped = Materials(scan).Single(row => row.Label == expected[1].Code)
            .Fields.Single(field => field.Field == CandidateLexicon.Description);
        Check.Require(wrapped.Evidence.Select(item => item.Locator.Row).OfType<int>().Distinct().Count() >= 2,
            "A wrapped description must cite both the component band and the actual continuation band.");
        Check.Require(scan.Issues.Contains(Errors.OcrRecordBoundariesUnverified.Code) &&
            JsonSerializer.Serialize(scan) == JsonSerializer.Serialize(Project(id, Wire.LocalPdfVersion, Scan())),
            "Reprojection keeps the technical warning and deterministic source keys and citations.");

        var transcript = Project(id, Wire.SpurPrefix + "synthetic", Markdown());
        CheckComponents(transcript, Components, visual: false);

        var untyped = Project(id, Wire.LocalPdfVersion, Scan("PROCESS INSTRUCTIONS"));
        Check.Require(!Materials(untyped).Any() && HasRaw(untyped, Components[0].Code),
            "A visually adjacent but non-BOM heading must not authorize the specialized component join.");

        var damaged = Project(id, Wire.LocalPdfVersion, Scan(ambiguous: true));
        Check.Require(Materials(damaged).Any(row => row.Label == Components[0].Code) &&
            !Materials(damaged).Any(row => row.Label == "TEST-CLIPPED-10") && HasRaw(damaged, "TEST-CLIPPED-10") &&
            Materials(damaged).Any(row => row.Label == "TEST-RECOVERED-11") &&
            !Materials(damaged).Any(row => row.Label == "TEST-CONFLICT-12") && HasRaw(damaged, "TEST-CONFLICT-12") &&
            Materials(damaged).All(row => row.Fields.All(value => value.Literal != "Unassigned Vendor")),
            "An absent or contradictory unit stays raw; never borrow orphan text or discard independent complete records.");
    }

    /// <summary>Check product identity, literal values, normalized quantities and physical evidence for every expected row.</summary>
    private static void CheckComponents(ObservationProjection value, Component[] expected, bool visual)
    {
        var rows = Materials(value).ToArray();
        Check.Require(rows.Select(row => row.Label).SequenceEqual(expected.Select(item => item.Code)),
            $"Read all and only complete components in physical order ({(visual ? "geometry" : "transcript")}): " +
            string.Join(", ", rows.Select(row => row.Label)));
        Check.Require(rows.Select(row => row.RowKey).Distinct(StringComparer.Ordinal).Count() == rows.Length,
            "Distinct printed components have stable independent output row keys.");
        foreach (var item in expected)
        {
            var row = rows.Single(candidate => candidate.Label == item.Code);
            CheckValue(row, CandidateFields.PartId, item.Code, visual);
            CheckValue(row, CandidateLexicon.Description, item.Description, visual);
            CheckValue(row, CandidateFields.Quantity, item.Quantity, visual);
            CheckValue(row, ObservationWire.Unit, item.Unit, visual);
            CheckValue(row, CandidateFields.Supplier, item.Vendor, visual);
            Check.Require(row.Fields.Single(field => field.Field == CandidateFields.Quantity) is
                { Normalized: var normalized, Unit: var unit, Evidence: var evidence } &&
                normalized == item.Quantity && unit == item.Unit && evidence.Any(e => e.Excerpt == item.Unit),
                $"Printed quantity for {item.Code} must keep an exact numeral and cite its same-row unit.");
            Check.Require(row.Fields.All(field => field.Field is not (CandidateFields.DeclaredOrigin or
                CandidateFields.DocumentConfirmedHs or CandidateFields.UnitCost or CandidateFields.ExtendedCost)),
                $"The component {item.Code} does not invent a cost, origin or reviewed classification.");
        }
    }

    /// <summary>Verify a field's literal, candidate state and visual or transcript locator, without granting review.</summary>
    private static void CheckValue(ObservationRow row, string key, string literal, bool visual)
    {
        var field = row.Fields.Single(value => value.Field == key);
        Check.Require(field is { Status: CandidateLexicon.Candidate, Literal: var observed, Evidence.Count: > 0 } &&
            observed == literal && field.Evidence.All(source => source.Locator is { Page: 1, Fragment: 1 } &&
                (visual ? source.Locator is { Row: > 0, Line: null } : source.Locator.Line is > 0)),
            $"{row.Label}/{key} must retain its exact literal and original {(visual ? "visual band" : "text line")}.");
    }

    /// <summary>Build invented physical boxes, including split baselines, an adjacent note column and a wrapped description.</summary>
    private static object Scan(string heading = Title, bool ambiguous = false)
    {
        List<Box> words = [.. Cell(32, 20, "SYNTHETIC EXAMPLE"),
            .. Cell(82, 20, heading), .. Cell(131, 20, "Part Number TEST-ASSY-99"),
            .. Cell(177, 20, "Revision D"), .. Cell(245, 20, Section),
            .. Cell(300, 40, "Item"), .. Cell(300, 247, "Description"), .. Cell(300, 725, "Qty"),
            .. Cell(318, 849, "UoM"), .. Cell(318, 975, "Supplier"), .. Cell(318, 1300, "Notes")];
        for (int index = 0; index < Components.Length; index++)
        {
            var item = Components[index];
            int y = 353 + index * 75;
            int valueY = y + (index == 2 ? 17 : 0);
            words.AddRange([.. Cell(y, 40, item.Code), .. Cell(y, 247, item.Description),
                .. Cell(valueY, 725, item.Quantity), .. Cell(valueY, 849, item.Unit), .. Cell(valueY, 975, item.Vendor)]);
            if (index == 1) words.AddRange(Cell(y + 18, 247, "size XL"));
            if (index == 4) words.AddRange(Cell(y, 1300, "fixture note"));
        }
        if (ambiguous)
            words.AddRange([.. Cell(1024, 40, "TEST-CLIPPED-10"), .. Cell(1024, 247, "Incomplete sleeve"),
                .. Cell(1024, 725, "4"), .. Cell(1024, 975, "Trial Firm"),
                .. Cell(1079, 40, "TEST-RECOVERED-11"), .. Cell(1079, 247, "Measured sleeve"),
                .. Cell(1079, 725, "5"), .. Cell(1079, 849, "ea"), .. Cell(1079, 975, "Demo Hardware"),
                .. Cell(1134, 40, "TEST-CONFLICT-12"), .. Cell(1134, 247, "Unit mismatch"),
                .. Cell(1134, 725, "8 kg"), .. Cell(1134, 849, "ea"), .. Cell(1134, 975, "Training Works")]);
        words.AddRange(Cell(1189, 40, "Signoff section"));
        if (ambiguous) words.AddRange([.. Cell(1189, 849, "ea"), .. Cell(1189, 975, "Unassigned Vendor")]);
        words.AddRange([.. Cell(1243, 40, "TEST-FOOTER-77"), .. Cell(1243, 247, "Text beyond the table"),
            .. Cell(1243, 725, "11"), .. Cell(1243, 849, "ea"), .. Cell(1243, 975, "Footer Vendor")]);
        var text = string.Join('\n', words.GroupBy(box => box.y).Select(band => string.Join(' ', band.OrderBy(box => box.x).Select(box => box.text))));
        return Page(text, words);
    }

    /// <summary>Build a separate synthetic SPUR publication with exact transcript column and line boundaries.</summary>
    private static object Markdown()
    {
        string[] text = ["# SYNTHETIC EXAMPLE", "## " + Title, "Part Number: TEST-ASSY-99", "Revision: D",
            "### " + Section, "| Item | Description | Qty | UoM | Supplier |",
            "| --- | --- | --- | --- | --- |",
            .. Components.Select(item => $"| {item.Code} | {item.Description} | {item.Quantity} | {item.Unit} | {item.Vendor} |"),
            "", "Signoff section"];
        return Page(string.Join('\n', text), []);
    }

    /// <summary>Expand a cell into non-overlapping word boxes with measured-looking widths at the supplied column.</summary>
    private static IEnumerable<Box> Cell(int y, int x, string value)
    {
        foreach (var word in value.Split(' '))
        {
            int width = word.Length * 10;
            yield return new(word, x, y, width, 27);
            x += width + 7;
        }
    }

    /// <summary>Project the supplied saved fragment with a real publication envelope and known OCR warning.</summary>
    private static ObservationProjection Project(Guid id, string reader, object fragment) =>
        DocumentObservationParser.Project(id, JsonSerializer.Serialize(new
        {
            documentId = id, version = Wire.Version, readerVersion = reader,
            fragments = new[] { fragment }, warnings = new[] { new { code = Errors.OcrRecordBoundariesUnverified.Code } }
        }), default);

    /// <summary>Create an OCR reading fragment for the first physical page and the supplied optional geometry.</summary>
    private static object Page(string text, IReadOnlyList<Box> words) =>
        new { method = Wire.Ocr, locator = new { kind = Wire.Page, page = 1 }, text, words };

    /// <summary>Select provisional material rows, as the business-facing document view does.</summary>
    private static IEnumerable<ObservationRow> Materials(ObservationProjection projection) =>
        projection.Rows.Where(row => row.Kind == ObservationWire.Material);

    /// <summary>Find preserved raw evidence that contains the supplied literal without treating it as a business field.</summary>
    private static bool HasRaw(ObservationProjection projection, string example) => projection.Rows
        .SelectMany(row => row.Fields).Any(field => field.Field == ObservationWire.SourceText &&
            field.Literal?.Contains(example, StringComparison.Ordinal) == true);

    /// <summary>An invented physical source row with individually specified expected literals.</summary>
    private sealed record Component(string Code, string Description, string Quantity, string Unit, string Vendor);

    /// <summary>A box serialized in the stored OCR wire shape.</summary>
    private sealed record Box(string text, int x, int y, int width, int height);
}
