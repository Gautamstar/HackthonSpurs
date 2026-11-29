using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Check that layout-aware vision publications preserve table and period evidence without changing old readings.</summary>
internal static class SpurTableChecks
{
    /// <summary>Exercise version dispatch, literal citations, empty cells, unsupported identifiers and scope breaks.</summary>
    internal static async Task RunAsync()
    {
        const string header = "| Item | Description | HTS |";
        const string row = "| AX-123 | Test washer | 7318.15 |";
        const string period = "7. Blanket period";
        const string dates = "From 2031-01-02 to 2031-12-30";
        var text = string.Join('\n', "Certification of Origin", period, dates, header, "|:---|---|---:|", "| | | |", "", row, "|---|---|---|",
            "| AZ-222 | Spare | |", "AX-333 Loose words 7326.90", "| AZ-444 | No active header | 7326.90 |");
        var id = Guid.NewGuid();
        var legacy = CandidateChecks.OcrResult(id, text);
        var old = await CandidateChecks.ProjectAsync(id, legacy);
        Check.Require(!old.Assertions.Any(a => a.RowContext is not null || a.Field is "validFrom" or "validTo"),
            "The new prompt rules must not reorder or change historical review targets.");
        var current = await CandidateChecks.ProjectAsync(id, legacy.Replace(Wire.SpurPrefix, Wire.SpurTablePrefix));
        var hs = current.Assertions.Single(a => a.Field == "suggestedHs");
        Check.Require(hs.NormalizedValue == "7318.15" && hs.RowContext is { HeaderLine: 4, RowLine: 8 } &&
            hs.Evidence.Select(e => e.Excerpt).SequenceEqual([row, header]) &&
            current.Assertions.Count(a => a.Field == "partId") == 2, "Keep the row, heading and blank HS intact.");
        foreach (var field in new[] { "validFrom", "validTo" })
        {
            var index = Enumerable.Range(0, current.Assertions.Count).Single(i => current.Assertions[i].Field == field);
            Check.Require(current.Assertions[index].NormalizedValue == (field == "validFrom" ? "2031-01-02" : "2031-12-30")
                && current.Assertions[index].Evidence.Select(e => e.Excerpt).SequenceEqual([period, dates])
                && current.IsDocumentHeaderAt(index, hs.RowContext!), "A split period must cite both adjacent original lines.");
        }
        const string declaration = "| Item | Description | Country of Origin |\n| ZZ-9 | Test kit | Various |";
        foreach (var periodRow in new[] { period + " | " + dates, "| " + period + " | " + dates + " |" })
        {
            var fixture = CandidateChecks.OcrResult(id, string.Join('\n', "Certification of Origin", periodRow, header, row));
            var projected = await CandidateChecks.ProjectAsync(id, fixture.Replace(Wire.SpurPrefix, Wire.SpurTablePrefix));
            var boundaries = projected.Assertions.Where(a => a.Field is "validFrom" or "validTo").ToArray();
            Check.Require(boundaries.Select(a => a.NormalizedValue).SequenceEqual(["2031-01-02", "2031-12-30"]) &&
                boundaries.All(a => a.Evidence.Single().Excerpt == periodRow), "Cite the literal two-cell period row.");
        }
        var widePeriod = await CandidateChecks.ProjectAsync(id, CandidateChecks.OcrResult(id, period + " | ignored | " + dates)
            .Replace(Wire.SpurPrefix, Wire.SpurTablePrefix));
        Check.Require(!widePeriod.Assertions.Any(a => a.Field is "validFrom" or "validTo"), "Do not cross unrelated metadata cells.");
        var ambiguous = await CandidateChecks.ProjectAsync(id, CandidateChecks.OcrResult(id,
            "| Item | HTS |\n| 1 | 7318.15 |\n| Item | HTS | HS Code |\n| AX-123 | 7318.15 | 7308.90 |")
            .Replace(Wire.SpurPrefix, Wire.SpurTablePrefix));
        Check.Require(!ambiguous.Assertions.Any(a => a.RowContext is not null), "Do not attach an ordinal or a duplicate code column.");
        var bands = await CandidateChecks.ProjectAsync(id, CandidateChecks.OcrResult(id,
            header + "\n|---|---|---|" + Wire.SpurBandBreak + row).Replace(Wire.SpurPrefix, Wire.SpurTablePrefix));
        Check.Require(!bands.Assertions.Any(a => a.RowContext is not null), "A transport band break must end the table.");
        var other = await CandidateChecks.ProjectAsync(id, CandidateChecks.OcrResult(id, declaration, period, dates)
            .Replace(Wire.SpurPrefix, Wire.SpurTablePrefix));
        Check.Require(other.Assertions.Single(a => a.Field == "declaredOrigin") is { NormalizedValue: null, Status: "unresolved" } &&
            !other.Assertions.Any(a => a.Field is "validFrom" or "validTo"), "Never borrow coverage across pages or invent a country.");
    }
}
