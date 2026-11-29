using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Tests;

/// <summary>Falsify source joins and omissions on invented visual, delimited and native-coordinate text.</summary>
internal static class PublishedTextObservationChecks
{
    /// <summary>Exercise located visual, transcript and CSV evidence and bounded reading behavior.</summary>
    internal static void Run()
    {
        Geometry();
        DocumentTariff();
        StandaloneTextDoesNotClassify();
        Transcript();
        Csv();
    }

    /// <summary>Separate confirmed-as-printed tariff codes from suggestions, blanks and malformed source values.</summary>
    private static void DocumentTariff()
    {
        var id = Guid.NewGuid();
        foreach (var (heading, value, expected) in new[] {
            ("Confirmed HS code", "7326.90", true), ("Código SA confirmado", "732690", true),
            ("Code SH confirmé", "7326.90", true), ("HS code", "7326.90", false),
            ("Confirmed HS code", "pending", false), ("Confirmed HS code", "", false) })
        {
            var text = $"Article|Lot|{heading}\nSYN-42|TEST-7|{value}";
            var result = Project(id, Wire.SpurTablePrefix + "synthetic", [Page(1, text, [])], []);
            var cited = result.Rows.Where(r => r.Kind == ObservationWire.Material).SelectMany(r => r.Fields)
                .Any(f => f.Field == CandidateFields.DocumentConfirmedHs && f.Status == CandidateLexicon.Candidate &&
                    f.Literal == value && f.Evidence.Any(e => e.Excerpt == heading) && f.Evidence.Any(e => e.Excerpt == value));
            Check.Require(cited == expected, "A document-classified code requires its actual printed heading and code.");
        }
    }

    /// <summary>Check visual coordinates, French aliases, independent pages, unread originals, and a clipped untyped span.</summary>
    private static void Geometry()
    {
        var id = Guid.NewGuid();
        object[] fragments = [
            Page(1, "BORDEREAU INVENTE\nArticle Lot Origine\nSYN-FLANGE L-A Mexique\nSYN-PIN L-B Inconnu",
                [.. Band(10, "BORDEREAU INVENTE"), .. Band(32, "Article", "Lot", "Origine"),
                    .. Band(57, "SYN-FLANGE", "L-A", "Mexique"), .. Band(82, "SYN-PIN", "L-B", "Inconnu")]),
            Page(2, "Article : SYN-FLANGE\nLot : L-A\nOrigine : Chine",
                [.. Band(15, "Article : SYN-FLANGE"), .. Band(38, "Lot : L-A"), .. Band(61, "Origine : Chine")]),
            Page(3, "PAGE ROGNEE\nArticle", [.. Band(15, "PAGE ROGNEE"), new("Article", 550, 45, 42, 10)])
        ];
        var warning = new { code = Errors.NoReadableText.Code, locator = new { kind = Wire.Page, page = 4 } };
        var projected = Project(id, Wire.LocalPdfVersion, fragments, [warning]);
        var statements = projected.Rows.Where(row => row.Locator is { Page: 1, Row: 3 or 4 }).ToArray();
        Check.Require(projected.Outcome == ObservationWire.Partial && statements.Length == 2 && statements.All(row => row.Kind == ObservationWire.SourceRow),
            "A partially identified optical source never invents a certificate from an untyped origin statement.");
        Check.Require(statements[0].Locator is { Page: 1, Row: 3, Line: null, Fragment: 1 } &&
            statements[0].Fields.Single(field => field.Field == CandidateFields.DeclaredOrigin) is
                { Literal: "Mexique", Normalized: "MX", Evidence: [{ Locator.Row: 3 }, { Locator.Row: 2 }] } &&
            statements[1].Fields.Single(field => field.Field == CandidateFields.DeclaredOrigin) is
                { Literal: "Inconnu", Normalized: null }, "Visual field citations point to the original value and header bands.");
        Check.Require(projected.Rows.Single(row => row.Locator is { Page: 2, Row: 3 }).Fields is
            [{ Field: CandidateFields.DeclaredOrigin, Literal: "Chine", Normalized: "CN", Evidence: [{ Locator.Row: 3 }] }],
            "A separate origin label is visible but is not another product declaration joined by proximity.");
        Check.Require(projected.Rows.Single(row => row.Locator is { Page: 3, Row: 2 }).Fields is
            [{ Field: ObservationWire.SourceText, Literal: "Article", Normalized: null }] &&
            projected.Rows.Single(row => row.Locator.Page == 4).Issues.Contains(Errors.NoReadableText.Code),
            "Unmappable, clipped and unread content remain located without guessing a missing value.");
        var physical = projected.Rows.Single(row => row.Locator is { Page: 3, Fragment: 3, Row: 2 });
        Check.Require(ObservedRowDetails.Project(physical, projected.ReaderVersion).UnavailableValue ==
            new ObservedUnavailableValue("Article"),
            "The actual geometry publication supplies one raw label and its original location before the API decoration.");
        var replay = Project(id, Wire.LocalPdfVersion, fragments, [warning]);
        Check.Require(JsonSerializer.Serialize(projected) == JsonSerializer.Serialize(replay),
            "Replaying the same reading keeps identical row IDs, order, issues and exact source evidence.");
    }

    /// <summary>Challenge ambiguous document titles and adjacent unbound values in real visual and transcript parsing.</summary>
    private static void StandaloneTextDoesNotClassify()
    {
        foreach (var (first, second, visual) in new[]
        {
            ("Article", "Obligations des parties.", true),
            ("Origin", "A section about the company.", false),
            ("Article", "PART-99", false),
            ("Article", "PART-99", true),
            ("SUP", "More text", true)
        })
        {
            var id = Guid.NewGuid();
            var projected = Project(id, Wire.LocalPdfVersion,
                [Page(1, first + "\n" + second, visual ? [.. Band(10, first), .. Band(34, second)] : [])], []);
            var rows = projected.Rows.Select(row => ObservedRowDetails.Project(row, projected.ReaderVersion)).ToArray();
            Check.Require(rows is [var a, var b] && a.Kind == ObservationWire.SourceRow && b.Kind == ObservationWire.SourceRow &&
                a.Fields is [{ Field: ObservationWire.SourceText, Normalized: null, Literal: var title }] && title == first &&
                b.Fields is [{ Field: ObservationWire.SourceText, Normalized: null, Literal: var neighbor }] && neighbor == second &&
                a.Locator != b.Locator &&
                a.UnavailableValue == (first == "SUP" ? null : new ObservedUnavailableValue(first)) &&
                b.UnavailableValue is null,
                "A homonym or neighboring identifier cannot classify, join or donate a value to the original physical text.");
        }
    }

    /// <summary>Keep both competing occurrences, independent repeated headings and unmapped transcript segments.</summary>
    private static void Transcript()
    {
        var id = Guid.NewGuid();
        var text = """
            Article|Lot|Origine|Origine|Fournisseur
            PART-1|L-A|Mexique|Canada|Fictive Company
            Article|Lot|Origine|Origine|Fournisseur
            PART-2|L-B|Inconnu||Imaginary Foundry
            Private-looking unsupported prose
            Origin: China
            Article|Lot|Origine|Document Type
            PART-3|L-C|Chine|Supplier Declaration
            """;
        var projected = Project(id, Wire.SpurTablePrefix + "synthetic", [Page(1, text, [])], []);
        var first = projected.Rows.Single(row => row.Locator.Line == 2);
        var alternatives = first.Fields.Where(field => field.Field == CandidateFields.DeclaredOrigin).ToArray();
        Check.Require(first.Kind == ObservationWire.SourceRow && first.ScopeKey is null && first.Locator.Row is null &&
            alternatives.Select(field => (field.Literal, field.Normalized, field.Status))
                .SequenceEqual([("Mexique", "MX", CandidateLexicon.Conflict), ("Canada", "CA", CandidateLexicon.Conflict)]) &&
            first.Fields.Any(field => field is { Field: CandidateFields.Supplier, Literal: "Fictive Company" }),
            "Literal occurrences and exact public field names survive normalization without electing a source.");
        var second = projected.Rows.Single(row => row.Locator.Line == 4);
        var origins = second.Fields.Where(field => field.Field == CandidateFields.DeclaredOrigin).ToArray();
        Check.Require(origins is [{ Normalized: null, Status: CandidateLexicon.Unresolved },
            { Normalized: null, Status: ObservationWire.Missing }] && origins.All(field =>
            field.Evidence.Any(evidence => evidence.Locator.Line == 3)),
            "Repeated header anchors to the new line; an explicitly blank different column cannot inherit a value.");
        Check.Require(projected.Rows.Single(row => row.Locator.Line == 5).Kind == ObservationWire.SourceRow,
            "Unsupported prose is a located fallback, not a manufactured value.");

        Check.Require(projected.Rows.Where(row => row.Kind == ObservationWire.Declaration).Single().Locator.Line == 8,
            "Only a physically co-located explicit and normalized declaration type can classify the row.");
    }

    /// <summary>Preserve row and column on native cell observations, including literal blanks and safe typed fields.</summary>
    private static void Csv()
    {
        var id = Guid.NewGuid();
        var projected = Project(id, Wire.FixtureVersion,
            [Cell(1, 1, "Référence"), Cell(1, 2, "Origine"), Cell(1, 3, "Fournisseur"),
             Cell(2, 1, "PART-1"), Cell(2, 2, ""), Cell(2, 3, "Invented supplier"),
             Cell(3, 1, "PART-2"), Cell(3, 2, "Mexique"), Cell(3, 3, "Invented supplier")], []);
        var first = projected.Rows.Single(row => row.Locator.Row == 2);
        var blank = first.Fields.Single(field => field.Field == CandidateFields.DeclaredOrigin);
        Check.Require(first.RowKey == "csvCell/2" && blank is { Literal: "", Status: ObservationWire.Missing,
            Evidence: [{ Locator: { Row: 2, Column: 2 } }, { Locator: { Row: 1, Column: 2 } }] } &&
            projected.Rows.Single(row => row.Locator.Row == 3).Fields.Any(field => field is
                { Field: CandidateFields.DeclaredOrigin, Normalized: "MX", Evidence: [{ Locator.Row: 3 }, { Locator.Row: 1 }] }),
            "Missing CSV data keeps exact row and column provenance; a subsequent row cannot supply it.");
    }

    /// <summary>Call the public parser with the expected id and an invented reader publication.</summary>
    private static ObservationProjection Project(Guid id, string reader, object[] fragments, object[] warnings) =>
        DocumentObservationParser.Project(id, JsonSerializer.Serialize(new
        {
            documentId = id, version = Wire.Version, readerVersion = reader, fragments, warnings
        }), CancellationToken.None);

    /// <summary>Build one bounded page fragment at page with the supplied transcript and exact raster word boxes.</summary>
    private static object Page(int page, string text, Word[] words) => new
    {
        method = Wire.Ocr, locator = new { kind = Wire.Page, page }, text,
        words = words.Select(word => new { text = word.Text, x = word.X, y = word.Y, width = word.Width, height = word.Height })
    };

    /// <summary>Build one literal CSV cell fragment at its original coordinate.</summary>
    private static object Cell(int row, int column, string text) => new
    {
        method = Wire.Native, locator = new { kind = Wire.CsvCell, row, column }, text
    };

    /// <summary>Place synthetic cells on a shared visual y coordinate with distinct observed starts.</summary>
    private static Word[] Band(int y, params string[] values) => values
        .Select((value, index) => new Word(value, 20 + 140 * index, y, value.Length * 6, 10)).ToArray();

    /// <summary>Represent an invented word and its non-overlapping source box.</summary>
    private sealed record Word(string Text, int X, int Y, int Width, int Height);
}
