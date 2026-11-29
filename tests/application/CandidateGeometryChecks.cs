using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Exercise additive reconstruction from invented, independently ordered render word boxes.</summary>
internal static class CandidateGeometryChecks
{
    /// <summary>Check aligned attribution, caution on ambiguous inputs, and the historical review identity prefix.</summary>
    internal static async Task RunAsync()
    {
        await ReadRowsAsync();
        await ReadWrappingAsync();
        await CheckHsPrecisionAsync();
        await CheckSeparatorsAsync();
        await CheckCompatibilityAsync();
    }

    /// <summary>Do not erase punctuation inside a box or join partial HS digits across a drawn border.</summary>
    private static async Task CheckSeparatorsAsync()
    {
        var id = Guid.NewGuid();
        Word[] words = [
            .. Band(20, "Part", "HS"),
            .. Band(45, "SEP-1"),
            new("9900 | 11", 160, 45, 45, 10),
            .. Band(68, "SEP-2", "9900"),
            new("|", 183, 62, 4, 20),
            new("22", 189, 68, 10, 10)];
        var projection = await CandidateChecks.ProjectAsync(id, Publication(id, Fragment(1, "Part\nHS", words)));
        var rows = projection.Assertions.Where(assertion => assertion.RowContext is not null).ToArray();
        Check.Require(rows.Length == 2 && rows.Single(item => item.Field == "suggestedHs") is
            { RawValue: "9900 | 11", NormalizedValue: null, Status: "unresolved" } &&
            rows.All(item => item.RawValue != "SEP-2"),
            "A boxed literal remains verbatim, and a drawn rule must not manufacture one value from opposite sides.");
    }

    /// <summary>Never compare a truncated code from an unsupported header or a value inconsistent with a six-digit header.</summary>
    private static async Task CheckHsPrecisionAsync()
    {
        var id = Guid.NewGuid();
        const string text = "Item\nHS tariff\nclassification\n(6-digit)";
        Word[] unsupported = [.. Band(20, "Item", "HS"), .. Band(34, null, "(8-digit)"), .. Band(56, "Y-80", "9900.22")];
        Word[] mismatched = [.. Band(20, "Item", "HTS"), .. Band(34, null, "(6-digit)"), .. Band(56, "Y-80", "9900.22.90")];
        Word[] inline = [.. Band(20, "Item", "HTS (6-digit)"), .. Band(48, "Y-80", "9900.22")];
        var result = await CandidateChecks.ProjectAsync(id, Publication(id,
            Fragment(1, text, unsupported), Fragment(2, text, mismatched), Fragment(3, text, inline)));
        var rows = result.Assertions.Where(item => item.RowContext is not null).ToArray();
        Check.Require(rows.All(item => item.RowContext!.Page >= 2) &&
            rows.Where(item => item.Field == "suggestedHs").ToArray() is
            [{ RawValue: "9900.22.90", NormalizedValue: null, Status: "unresolved" }, { NormalizedValue: "9900.22" }],
            "An eight-digit heading must not validate a six-digit value, or vice versa.");
    }

    /// <summary>Distinguish repeated HS codes by observed part, preserve blank cells, and never infer a component basis.</summary>
    private static async Task ReadRowsAsync()
    {
        var id = Guid.NewGuid();
        const string transcript = "Product\nLine\nPart\nDescription\nHTS Code\nComponent HS\nCountry of Origin\n";
        Word[] words = [
            .. Band(25, "Product", "Line", "Part", "Description", "HTS Code", "Component HS", "Country of Origin"),
            .. Band(49, "AB-1", "2", "X-40", "Valve", "9900.11", "9900.22", "Various / unknown"),
            .. Band(62, null, null, null, "finished assembly"),
            .. Band(84, "AB-2", "3", "X-41", null, "9900.11"),
            .. Band(104, null, null, null, null, "9900.33", null, "Canada"),
            .. Band(122, "Notes:", null, "X-43", null, "9900.44", null, "Mexico"),
            .. Band(140, "AB-5", "6", "X-45", null, "9900.22", null, "Mexico")];
        var one = await CandidateChecks.ProjectAsync(id, Publication(id, Fragment(1, transcript, words.Reverse())));
        var two = await CandidateChecks.ProjectAsync(id, Publication(id, Fragment(1, transcript, words)));
        var rows = one.Assertions.Where(item => item.RowContext is not null).GroupBy(item => item.RowContext).ToArray();
        Check.Require(JsonSerializer.Serialize(one) == JsonSerializer.Serialize(two) && rows.Length == 2 &&
            rows[0].Key is { Page: 1, FragmentOrdinal: 1, HeaderLine: 1, RowLine: 2, Geometry: true } &&
            rows[1].Key is { RowLine: 4, Geometry: true },
            "Visual coordinates and assertion order must not depend on input word order; continuations and notes are not rows.");
        Check.Require(rows[0].Any(item => item is { Field: "declaredOrigin", RawValue: "Various / unknown", NormalizedValue: null,
            Status: "unresolved" }) && rows[1].All(item => item.Field != "declaredOrigin"),
            "Unknown origin is an unresolved literal and a blank origin never takes a neighbor's country.");
        foreach (var (row, expectedPart) in rows.Zip(new[] { "X-40", "X-41" }))
        {
            var hs = row.Single(item => item.Field == "suggestedHs");
            Check.Require(hs.NormalizedValue == "9900.11" && hs.Evidence.Select(item => item.Excerpt)
                .SequenceEqual(["9900.11", "HTS Code", expectedPart]) && hs.Evidence.All(item => item.Locator.Page == 1),
                "Cite original page, code, heading, and distinguishing part without interpreting component HS.");
        }
        Check.Require(one.Assertions.All(item => item.RawValue is not "9900.33" and not "X-43" and not "X-45"),
            "Orphan cells and everything after the explicit notes boundary cannot acquire a row identity.");
    }

    /// <summary>Read a multi-line explicit heading, but abstain for a qualified HS basis, bad geometry, and missing anchors.</summary>
    private static async Task ReadWrappingAsync()
    {
        var id = Guid.NewGuid();
        const string text = "Item\nDescription\nHS tariff\nclassification\n(6-digit)\nY-80\n9900.22";
        Word[] page1 = [
            .. Band(20, "Item", "Customer part no.", "Description", "HS tariff"),
            new("|", 429, 15, 5, 20),
            .. Band(34, null, null, null, "classification"),
            .. Band(48, null, null, null, "(6-digit)"),
            .. Band(70, "Y-80", "CUS-100", "Fixture", "9900.22"),
            new("|", 429, 65, 5, 20),
            .. Band(119, "Z-92", "CUS-102", "Footnote", "9900.11")];
        Word[] page2 = [
            .. Band(20, "Part", "Description", "HS"),
            .. Band(34, null, null, "of component"),
            .. Band(56, "Y-81", "Fixture", "9900.11"),
            .. Band(81, null, null, "9900.33")];
        Word[] page6 = [.. Band(20, "Item", "Part Number", "HS"), .. Band(45, "Y-83", "Y-84", "9900.11")];
        Word[] page7 = [.. Band(20, "Customer part no.", "HS"), .. Band(45, "CUS-104", "9900.11")];
        var result = await CandidateChecks.ProjectAsync(id, Publication(id, Fragment(1, text, page1),
            Fragment(2, text, page2), Fragment(3, text, null), Fragment(4, text, page1.Append(new("Bad", 5, 12, 0, 4))),
            Fragment(5, text, Band(42, "Y-82", "Fixture", "9900.22")), Fragment(6, text, page6), Fragment(7, text, page7)));
        var rows = result.Assertions.Where(item => item.RowContext is not null).ToArray();
        var code = rows.Single(item => item.Field == "suggestedHs");
        Check.Require(rows.Length == 2 && code.RowContext is { Page: 1, FragmentOrdinal: 1, HeaderLine: 1, RowLine: 4, Geometry: true } &&
            code.Evidence.Select(item => item.Excerpt).SequenceEqual(["9900.22", "HS tariff", "classification", "(6-digit)", "Y-80"]) &&
            rows.Single(item => item.Field == "partId").NormalizedValue == "Y-80",
            "Only compatible heading fragments can supply a code; do not transfer customer aliases, conflicting anchors, or other pages.");
    }

    /// <summary>Retain exact historical review IDs and reject a partial geometry suffix when it exceeds its input budget.</summary>
    private static async Task CheckCompatibilityAsync()
    {
        var id = Guid.NewGuid();
        var reads = new ProductProofPublications();
        var list = new CandidateReviewQueries(new ReviewSources(new ExtractEvidenceCandidates(reads)), reads);
        const string explicitTable = "SUPPLIER DECLARATION\nValid to: 2031-04-05\nPart | HS code\nLEG-10 | 9900.11";
        const string undelimited = "Part\nHTS\nGEO-21\n9900.22";
        Word[] geometry = [.. Band(25, "Part", "HTS"), .. Band(48, "GEO-21", "9900.22")];
        reads.Publications[id] = Publication(id, Fragment(1, explicitTable, null), Fragment(2, undelimited, null));
        var baseline = (await list.ListAsync(id, 0, 50, default)).Value!.Items;
        reads.Publications[id] = Publication(id, Fragment(1, explicitTable, geometry), Fragment(2, undelimited, geometry));
        var extended = (await list.ListAsync(id, 0, 50, default)).Value!.Items;
        Check.Require(baseline.Count == 4 && extended.Count == 6 &&
            extended.Take(baseline.Count).Select(item => item.AssertionId).SequenceEqual(baseline.Select(item => item.AssertionId)) &&
            !JsonSerializer.Serialize(baseline).Contains("Geometry", StringComparison.Ordinal) &&
            extended.Skip(baseline.Count).All(item => item.Source.RowContext is { Page: 2, Geometry: true }),
            "A literal table wins over geometry on its fragment, and all preexisting review identities remain unchanged.");
        var overflow = Publication(id, Fragment(1, explicitTable, null), Fragment(2, undelimited, geometry),
            Fragment(3, undelimited, Enumerable.Repeat(geometry[0], Policy.MaxOcrWordsPerPage + 1)));
        var retained = await CandidateChecks.ProjectAsync(id, overflow);
        Check.Require(retained.ExtensionOmitted && JsonSerializer.Serialize(retained.Assertions) ==
            JsonSerializer.Serialize(baseline.Select(item => item.Source)),
            "A geometry budget overflow discards only its entire suffix and keeps prior delimited and metadata assertions.");
    }

    /// <summary>Build synthetic box words from left-aligned cells with realistic intra-cell gaps and subpixel variation.</summary>
    private static IEnumerable<Word> Band(int y, params string?[] cells)
    {
        for (int index = 0; index < cells.Length; index++)
        {
            double x = 20 + index * 140;
            foreach (var token in cells[index]?.Split(' ') ?? [])
            {
                double width = token.Length * 5d;
                yield return new(token, x, y + index % 3 - 0.25, width, 10);
                x += width + 3;
            }
        }
    }

    /// <summary>Create one page fragment with independent raw OCR text and optional synthetic word boxes.</summary>
    private static object Fragment(int page, string text, IEnumerable<Word>? words) => new
    {
        method = "ocr", locator = new { kind = "page", page }, text,
        words = words?.Select(word => new { text = word.Text, x = word.X, y = word.Y, width = word.Width, height = word.Height })
    };

    /// <summary>Serialize an invented committed reading without calling a service or reopening an original.</summary>
    private static string Publication(Guid id, params object[] fragments) =>
        JsonSerializer.Serialize(new { documentId = id, version = Wire.Version, readerVersion = "synthetic", fragments });

    private sealed record Word(string Text, double X, double Y, double Width, double Height);
}
