using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Check a cited native header independently of unsupported page text and of origin proof.</summary>
internal static class PrintedHeaderChecks
{
    /// <summary>Verify exact type, printed metadata and source lines; refuse ambiguous, mixed or unrelated evidence.</summary>
    internal static void Run()
    {
        const string head = "Calibration Certificate";
        const string number = "Certificate SYN-4709";
        const string date = "Date 2026-10-04";
        var good = Project(head + "\n\n" + number + "\n" + date);
        var record = good.Rows.Single(r => r.RowKey.EndsWith(PrintedRecord.KeySuffix));
        Check.Require(good.Outcome == ObservationWire.Partial && record.Kind == ObservationWire.SourceRow &&
            good.Rows.All(r => r.Kind != ObservationWire.Material && r.Kind != ObservationWire.Declaration) &&
            record.Fields.Any(f => f.Field == CandidateFields.DocumentType && f.Normalized == "calibration_certificate" &&
                f.Evidence is [{ Locator.Line: 1 }]) &&
            record.Fields.Any(f => f.Normalized == "SYN-4709" && f.Evidence is [{ Locator.Line: 3, Excerpt: number }]) &&
            record.Fields.Any(f => f.Normalized == "2026-10-04" && f.Evidence is [{ Locator.Line: 4, Excerpt: date }]),
            "A printed certificate header is a cited source record, never a material, origin claim, or full business result.");
        foreach (var input in new[] { head, head + "\nDate 2026-02-31", "Please send us a calibration certificate\n" + number,
            head + "\n" + number + "\nCertificate SYN-9931", head + "\n" + number + "\nPurchase Order" })
            Check.Require(Project(input).Rows.All(r => !r.RowKey.EndsWith(PrintedRecord.KeySuffix)),
                "A bare mention, invalid date or conflict must not classify a printed record.");
        Check.Require(Project(head + "\n" + number, true).Rows.All(r => !r.RowKey.EndsWith(PrintedRecord.KeySuffix)),
            "The single-page rule must not join two fragments.");
    }

    /// <summary>Publish synthetic native PDF text with optional continuation without invoking any file reader.</summary>
    private static ObservationProjection Project(string text, bool continuation = false)
    {
        var id = Guid.NewGuid();
        var fragments = (continuation ? new[] { text, "Unrelated following page" } : [text])
            .Select((s, i) => new { locator = new { kind = Wire.Page, page = i + 1 }, text = s });
        return DocumentObservationParser.Project(id, JsonSerializer.Serialize(new
        {
            documentId = id, version = Wire.Version, readerVersion = Wire.LocalPdfVersion,
            fragments, warnings = Array.Empty<string>()
        }), default);
    }
}
