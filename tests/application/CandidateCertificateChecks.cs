using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Exercise explicit certificate types and validity using only invented text and physical geometry.</summary>
internal static class CandidateCertificateChecks
{
    private const string Title = "Certification of Origin — CERT-TEST-42 — 2030-12-01";
    private const string Period = "  7. Blanket period From 2031-01-02 to 2031-12-30  ";
    private const string Head = "Part | HS code";
    private const string Row = "CERT-PART-10 | 7318.15";

    /// <summary>Check both layout lanes, old assertion identity stability, and fail-closed metadata associations.</summary>
    internal static async Task RunAsync()
    {
        await ReadLiteralAsync();
        await ReadVisualAsync();
        await RejectAmbiguousScopeAsync();
        await RejectUnplacedPeriodAsync();
        await RejectImplicitEndpointsAsync();
    }

    /// <summary>Keep an explicit document classification and both dates, with their full literal lines and one verified scope.</summary>
    private static async Task ReadLiteralAsync()
    {
        var id = Guid.NewGuid();
        var text = string.Join('\n', "Synthetic Operations", Title, Period, Head, Row, "CERT-PART-20 | 7326.90");
        var result = await CandidateChecks.ProjectAsync(id, CandidateChecks.OcrResult(id, text, string.Join('\n', Head, Row)));
        var metadata = Metadata(result);
        Check.Require(metadata.Select(item => (item.Field, item.RawValue, item.NormalizedValue, item.Evidence.Single().Excerpt))
            .SequenceEqual([
                ("documentType", "Certification of Origin", "origin_certificate", Title),
                ("validFrom", "2031-01-02", "2031-01-02", Period),
                ("validTo", "2031-12-30", "2031-12-30", Period)]),
            "The certificate itself and distinct from/to endpoints must cite their original full lines, never the title's issue date.");
        foreach (var row in Rows(result))
        {
            var scoped = Scoped(result, row);
            Check.Require(row.Page == 1 ? scoped.SequenceEqual(metadata) : scoped.Length == 0,
                "Literal metadata applies to every row of its certified table, not to another page's identical part.");
            Check.Require(!result.HasUnboundCertificateFor(row), "A separate page is not an ambiguous certificate in this row's fragment.");
        }
    }

    /// <summary>Require exact original word-band matches and preserve existing physical-review sources ahead of new metadata.</summary>
    private static async Task ReadVisualAsync()
    {
        var id = Guid.NewGuid();
        var text = string.Join('\n', "Synthetic Operations", "", Title, "", Period, "", "Part", "HS code", "CERT-PART-10", "7318.15");
        Word[] words = [.. Band(20, "Synthetic Operations"), .. Band(40, Title), .. Band(58, Period.Trim()),
            .. Band(76, "Part", "HS code"), .. Band(103, "CERT-PART-10", "7318.15")];
        var result = await CandidateChecks.ProjectAsync(id, Publication(id, Fragment(1, text, words)));
        var withoutMetadata = await CandidateChecks.ProjectAsync(id, Publication(id,
            Fragment(1, text.Replace(Title, "Cover").Replace(Period, "Preface"), words)));
        var row = Rows(result).Single();
        Check.Require(row is { Geometry: true, HeaderLine: 4, RowLine: 5 } &&
            Scoped(result, row).SequenceEqual(Metadata(result)) && Scoped(result, row).Length == 3 &&
            !result.HasUnboundCertificateFor(row),
            "Visual scope must align unique literal bands even when transcript line ordinals do not match.");
        Check.Require(JsonSerializer.Serialize(result.Assertions.Take(2)) == JsonSerializer.Serialize(withoutMetadata.Assertions) &&
            result.Assertions.Count == withoutMetadata.Assertions.Count + 3,
            "New metadata must append after all preexisting assertions and preserve their exact review payloads.");
        var mismatched = await CandidateChecks.ProjectAsync(id, Publication(id,
            Fragment(1, text.Replace(Title, Title.Replace("42", "43")), words)));
        var mismatch = Rows(mismatched).Single();
        Check.Require(Metadata(mismatched).Length == 3 && Scoped(mismatched, mismatch).Length == 0 &&
            mismatched.HasUnboundCertificateFor(mismatch),
            "Raw text remains independently reviewable but cannot qualify a visual row without a corroborating title band.");
    }

    /// <summary>Expose a recognizable title without assigning it to multiple headings or another fragment at the same page number.</summary>
    private static async Task RejectAmbiguousScopeAsync()
    {
        var id = Guid.NewGuid();
        var result = await CandidateChecks.ProjectAsync(id, Publication(id,
            Fragment(1, string.Join('\n', Title, Period, Head, Row, "", Head, "CERT-PART-20 | 7326.90"), []),
            Fragment(1, string.Join('\n', Head, Row), [])));
        Check.Require(Metadata(result).Length == 3 && Rows(result).Length == 3 && Rows(result).All(row =>
            Scoped(result, row).Length == 0 && (row.FragmentOrdinal == 1) == result.HasUnboundCertificateFor(row)),
            "Multiple compatible tables make a title ambiguous; even the same page number does not bridge fragment scopes.");

        var duplicate = await CandidateChecks.ProjectAsync(id, CandidateChecks.OcrResult(id,
            string.Join('\n', Title, Period, Title, Head, Row)));
        var only = Rows(duplicate).Single();
        Check.Require(Scoped(duplicate, only).Length == 0 && duplicate.HasUnboundCertificateFor(only),
            "Two matching formal titles on one fragment do not establish which certification owns the row.");
    }

    /// <summary>Refuse to rely only on one visible interval when a competing literal interval has no verified placement.</summary>
    private static async Task RejectUnplacedPeriodAsync()
    {
        var id = Guid.NewGuid();
        const string alternative = "Blanket period From 2032-01-02 to 2032-12-30";
        var text = string.Join('\n', Title, Period, alternative, "Part", "HS code", "CERT-PART-10", "7318.15");
        Word[] words = [.. Band(20, Title), .. Band(42, Period.Trim()), .. Band(80, "Part", "HS code"),
            .. Band(107, "CERT-PART-10", "7318.15")];
        var result = await CandidateChecks.ProjectAsync(id, Publication(id, Fragment(1, text, words)));
        var row = Rows(result).Single();
        Check.Require(Metadata(result).Length == 5 && Scoped(result, row).Length == 0 &&
            result.HasUnboundCertificateFor(row),
            "A second unresolved-placement validity period must block the whole certificate scope, not silently select the first.");
    }

    /// <summary>Keep calendar and evidence boundaries, and do not invent an omitted or ambiguous endpoint.</summary>
    private static async Task RejectImplicitEndpointsAsync()
    {
        var id = Guid.NewGuid();
        var result = await CandidateChecks.ProjectAsync(id, CandidateChecks.OcrResult(id,
            string.Join('\n', Title, "Blanket period From 2031-01-02", "Issued on: 2030-12-01",
                "8. Blanket period From 04/05/2031 through 31/12/2031", Head, Row)));
        var metadata = Scoped(result, Rows(result).Single());
        Check.Require(metadata.Count(item => item.Field == "validFrom") == 1 &&
            metadata.Single(item => item.Field == "validFrom") is { Status: "unresolved", NormalizedValue: null } &&
            metadata.Single(item => item.Field == "validTo").NormalizedValue == "2031-12-31" &&
            metadata.Single(item => item.Field == "documentDate").NormalizedValue == "2030-12-01",
            "An issue date and a one-sided phrase are not a closed blanket period, and ambiguous slash dates stay unresolved.");

        var explicitRange = await CandidateChecks.ProjectAsync(id, CandidateChecks.OcrResult(id,
            string.Join('\n', "Document type: Origin certificate", "Valid from: 2031-01-02", "Valid until: 2031-12-30", Head, Row)));
        Check.Require(Scoped(explicitRange, Rows(explicitRange).Single()).Select(item => item.Field)
            .Order().SequenceEqual(["documentType", "validFrom", "validTo"]),
            "Independent, explicitly labelled validity bounds can support the same certified preamble.");
    }

    /// <summary>Return independently observed table rows in projection order.</summary>
    private static CandidateRowContext[] Rows(CandidateProjection result) => result.Assertions
        .Select(item => item.RowContext).OfType<CandidateRowContext>().Distinct().ToArray();

    /// <summary>Return standalone assertions associated with the specified table provenance, not just page equality.</summary>
    private static CandidateAssertion[] Scoped(CandidateProjection result, CandidateRowContext row) => result.Assertions
        .Where((_, ordinal) => result.IsDocumentHeaderAt(ordinal, row)).ToArray();

    /// <summary>Return independently reviewable non-row assertions from the synthetic certificates.</summary>
    private static CandidateAssertion[] Metadata(CandidateProjection result) => result.Assertions
        .Where(item => item.RowContext is null).ToArray();

    /// <summary>Build synthetic word boxes for one visual band with independent left-aligned cells.</summary>
    private static IEnumerable<Word> Band(int y, params string[] cells)
    {
        for (int index = 0; index < cells.Length; index++)
        {
            double x = 20 + index * 300;
            foreach (var word in cells[index].Split(' '))
            {
                double width = word.Length * 4d;
                yield return new(word, x, y, width, 10);
                x += width + 3;
            }
        }
    }

    /// <summary>Create one synthetic OCR fragment from literal text and independent word locations.</summary>
    private static object Fragment(int page, string text, Word[] words) => new
    {
        method = "ocr", locator = new { kind = "page", page }, text,
        words = words.Select(word => new { text = word.Text, x = word.X, y = word.Y, width = word.Width, height = word.Height })
    };

    /// <summary>Serialize a committed, fabricated result that never invokes an OCR provider.</summary>
    private static string Publication(Guid id, params object[] fragments) =>
        JsonSerializer.Serialize(new { documentId = id, version = Wire.Version, readerVersion = "synthetic", fragments });

    private sealed record Word(string Text, double X, double Y, double Width, double Height);
}
