using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Verify that absent and physically unrelated values cannot become known observations or authority.</summary>
internal static class ObservedUnavailableLabelChecks
{
    /// <summary>Exercise the read-only row mapper against exact aliases and false-positive controls.</summary>
    internal static void Run()
    {
        var visual = new ObservationLocator(Wire.Page, Page: 3, Fragment: 3, Row: 2);
        var lone = Raw(visual, "Article");
        var positive = ObservedRowDetails.Project(lone, Wire.LocalPdfVersion);
        Check.Require(positive.UnavailableValue == new ObservedUnavailableValue(CandidateFields.PartId, "Article") &&
            positive.Fields == lone.Fields && positive.Issues == lone.Issues && positive.Locator == lone.Locator &&
            positive.RowKey == lone.RowKey, "The exact label is supplemental; the immutable row, coordinates and fields remain untouched.");
        var transcript = new ObservationLocator(Wire.Page, Page: 3, Fragment: 3, Line: 2);
        Check.Require(ObservedRowDetails.Project(Raw(transcript, "Part number"), Wire.SpurPrefix + "fixture").UnavailableValue ==
            new ObservedUnavailableValue(CandidateFields.PartId, "Part number"),
            "Exact known labels may use independent transcript coordinates without confusing them with visual bands.");

        var available = new ObservationField(CandidateFields.PartId, "PART-21", "PART-21", null,
            CandidateLexicon.Candidate, [new(visual, "Article: PART-21")]);
        ObservationRow[] controls =
        [
            lone with { Kind = ObservationWire.Header },
            lone with { Kind = ObservationWire.DocumentContext },
            lone with { ScopeKey = "different-scope" },
            lone with { Issues = [ObservationWire.PossibleCrop] },
            lone with { Fields = [available] },
            lone with { Fields = [lone.Fields[0], available] },
            lone with { Fields = [lone.Fields[0], lone.Fields[0]] },
            lone with { Label = "Article:" },
            lone with { Fields = [lone.Fields[0] with { Evidence = [new(visual, "ARTICLE")] }] },
            lone with { Fields = [lone.Fields[0] with { Evidence = [new(visual, "Article"), new(visual, "Article")] }] },
            Raw(visual, "PAGE ROGNEE"), Raw(visual, "Document Type: Invoice"),
            Raw(visual, "Article?"), Raw(visual, "Article / Lot"), Raw(visual, "Article PART-21"),
            Raw(visual, "Item"), Raw(visual, "Address"), Raw(visual, "Article\t"),
            Raw(visual with { Row = null }, "Article"), Raw(visual with { Line = 2 }, "Article")
        ];
        foreach (var row in controls)
            Check.Require(ObservedRowDetails.Project(row, Wire.LocalPdfVersion).UnavailableValue is null,
                "Headings, classified values, unlocated text, context-only labels and non-exact literals must not invent a gap.");

        foreach (var where in new[] { visual with { Page = 2 }, visual with { Fragment = 2 }, visual with { Row = 1 }, transcript })
            Check.Require(ObservedRowDetails.Project(lone with
            {
                Fields = [lone.Fields[0] with { Evidence = [new(where, "Article")] }]
            }, Wire.LocalPdfVersion).UnavailableValue is null,
                "Reject evidence from a different page, fragment, band or transcript coordinate space.");

        Check.Require(ObservedRowDetails.Project(lone, Wire.WorkbookVersion).UnavailableValue is null &&
            ObservedRowDetails.Project(lone, Wire.CsvVersion).UnavailableValue is null &&
            ObservedRowDetails.Project(lone, null).UnavailableValue is null,
            "Non-OCR reader publications cannot emit the standalone label disclosure.");

        using var mapped = JsonDocument.Parse(JsonSerializer.Serialize(positive, JsonSerializerOptions.Web));
        using var omitted = JsonDocument.Parse(JsonSerializer.Serialize(ObservedRowDetails.Project(controls[0],
            Wire.LocalPdfVersion), JsonSerializerOptions.Web));
        Check.Require(mapped.RootElement.GetProperty("unavailableValue").EnumerateObject().Select(item => item.Name)
            .SequenceEqual(["field", "label"]) && !omitted.RootElement.TryGetProperty("unavailableValue", out _),
            "The wire carries only field and literal label, or omits the property completely.");
    }

    /// <summary>Construct the existing immutable raw OCR row shape using an exact synthetic coordinate and literal.</summary>
    private static ObservationRow Raw(ObservationLocator at, string literal) =>
        new("source/location", ObservationWire.SourceRow, null, literal, at,
            [new(ObservationWire.SourceText, literal, null, null, ObservationWire.Observed, [new(at, literal)])],
            [ObservationWire.Unattributed]);
}
