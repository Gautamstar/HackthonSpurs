using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

internal static class CandidateExtensionChecks
{
    /// <summary>Exercise extended OCR claims, independent row boundaries and compatibility on budget overflow.</summary>
    internal static async Task RunAsync()
    {
        await CheckTableAsync();
        await CheckMetadataAsync();
        await CheckBudgetAsync();
    }

    /// <summary>Keep exact transcript lines, independently scoped records and unresolved alternatives in a table.</summary>
    private static async Task CheckTableAsync()
    {
        string header = " | Product | Line | Part | Lot | Supplier ID | HS code | Origin | Valid To |";
        string row = " | PROD-1 | LN-2 | PART-3 | LOT-1 | SUP-4 | 7318.15 | Canada | 31/12/2030 |";
        var id = Guid.NewGuid();
        var result = await CandidateChecks.ProjectAsync(id, CandidateChecks.OcrResult(id, string.Join('\n', new[]
        {
            header, "| ----- | ---- | ---- | --- | ----------- | ------- | ------ | -------- |",
            row, row,
            "| PROD-1 | LN-3 | PART-4 | LOT-2 | SUP-4 | 8544.42 | Canada/Mexico | 03/04/2031 |",
            "| Total | LN-3 | PART-4 | LOT-2 | SUP-4 | 8544.42 | Canada | 2031-12-31 |",
            row,
            "Part\tHS code\tHS code\tManufactured in",
            "DIFF-4\t7318.15\t7326.90\tMexique",
            "TOO\tFEW\tCOLUMNS",
            "SKIP-5\t7318.15\t7326.90\tMexique",
            "Part | HS code",
            "Notes | 8544.42",
            "NOT-A-ROW | 7318.15"
        }), row, "Supplier Address | Country of origin\nWarehouse | Canada"));

        var groups = result.Assertions.Where(item => item.RowContext is not null).GroupBy(item => item.RowContext).ToArray();
        Check.Require(groups.Select(group => group.Key).SequenceEqual([
            new(1, 1, 1, 3), new(1, 1, 1, 4), new(1, 1, 1, 5), new(1, 1, 8, 9)]),
            "Repeated literal rows, a new heading and other pages must stay separate; summary and bad-width close the table.");
        Check.Require(groups[0].Count() == 8 && groups[0].All(assertion => assertion.Evidence is [var observed, var heading] &&
            observed.Excerpt == row && heading.Excerpt == header && observed.Locator == heading.Locator &&
            observed.Locator is { Kind: "page", Page: 1, Sheet: null, Range: null }),
            "Every aligned assertion must carry both complete literal transcript lines with original page locator.");
        Check.Require(groups[0].Any(item => item is { Field: "validTo", RawValue: "31/12/2030", NormalizedValue: "2030-12-31" }) &&
            groups[0].Any(item => item is { Field: "declaredOrigin", RawValue: "Canada", NormalizedValue: "CA" }) &&
            groups[2].Count(item => item.Status == "unresolved" && item.Field is "validTo" or "declaredOrigin") == 2,
            "Keep explicit ambiguous reporting on the source row without approving a date or country.");
        Check.Require(groups[3].Count(item => item.Field == "suggestedHs" && item.Status == "conflict") == 2 &&
            groups[3].Any(item => item is { Field: "manufacturingOrigin", NormalizedValue: "MX" }),
            "Keep conflicting codes and preserve declared versus manufacturing origin bases.");
    }

    /// <summary>Check explicit types and dates without accepting ambiguous calendars, generic dates or page-wide identity.</summary>
    private static async Task CheckMetadataAsync()
    {
        var id = Guid.NewGuid();
        var result = await CandidateChecks.ProjectAsync(id, CandidateChecks.OcrResult(id,
            """
            CERTIFICATE OF ORIGIN
            Issue date: 28 novembre 2025
            Valid until: 2028-02-29
            Date: 2025-11-28
            Received date: 2025-11-28
            Part | HS code
            P-10 | 7318.15
            Valid until: 2029-02-29
            Part | HS code
            P-20 | 7326.90
            """,
            """
            Valid through: 01/02/2030; Document type: unsupported prose
            Type de document : Certificat d’origine
            Date d’émission : 2025/04/03
            Part | HS code
            P-30 | 8544.42
            """));
        var metadata = result.Assertions.Where(item => item.RowContext is null).ToArray();
        Check.Require(metadata.Select(item => (item.Field, item.NormalizedValue, item.Status)).SequenceEqual([
            ("documentType", "origin_certificate", "candidate"), ("documentDate", "2025-11-28", "candidate"),
            ("validTo", "2028-02-29", "candidate"), ("validTo", null, "unresolved"),
            ("validTo", null, "unresolved"), ("documentType", null, "unresolved"),
            ("documentType", "origin_certificate", "candidate"), ("documentDate", "2025-04-03", "candidate")]),
            "Recognize exact literal type or explicit documentary date; keep non-leap, ambiguous and unsupported values unresolved.");
        Check.Require(metadata[0].Evidence.Single().Excerpt == "CERTIFICATE OF ORIGIN" &&
            metadata[6].Evidence.Single().Locator.Page == 2 &&
            metadata[6].Evidence.Single().Excerpt == "Type de document : Certificat d’origine",
            "Standalone claims remain independently reviewable on their actual page, not attributed to a table or other page.");
        var rows = result.Assertions.Where(item => item.Field == "partId").Select(item => item.RowContext!).ToArray();
        var ordinals = result.Assertions.Select((_, ordinal) => ordinal).ToArray();
        Check.Require(rows.Length == 3 && ordinals.Where(ordinal => result.IsDocumentHeaderAt(ordinal, rows[0]))
            .Select(ordinal => result.Assertions[ordinal]).SequenceEqual(metadata.Take(3)) &&
            rows.Skip(1).All(row => !ordinals.Any(ordinal => result.IsDocumentHeaderAt(ordinal, row))),
            "Explicit first-table header metadata must not qualify a second table or an entire receipt that spans pages.");
    }

    /// <summary>Expose overflow as a truthful legacy-only projection while preserving its complete, unmodified prefix.</summary>
    private static async Task CheckBudgetAsync()
    {
        var id = Guid.NewGuid();
        const string line = "HS: 7318.15\n";
        var pages = Enumerable.Repeat(string.Concat(Enumerable.Repeat(line, 1000)), Policy.MaxCandidateAssertions / 1000).ToArray();
        var baseline = await CandidateChecks.ProjectAsync(id, CandidateChecks.OcrResult(id, pages));
        pages[0] = "Document type: Supplier declaration\n" + pages[0];
        var extended = await CandidateChecks.ProjectAsync(id, CandidateChecks.OcrResult(id, pages));
        Check.Require(!baseline.ExtensionOmitted && extended.ExtensionOmitted &&
            baseline.Assertions.Count == Policy.MaxCandidateAssertions &&
            JsonSerializer.Serialize(baseline.Assertions) == JsonSerializer.Serialize(extended.Assertions),
            "An appended overbudget suffix cannot truncate previously reviewable legacy assertions.");
    }
}
