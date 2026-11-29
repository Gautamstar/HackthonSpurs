using System.Text.Json;
using System.Text.RegularExpressions;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Extend an unambiguous single-page exporter/producer certificate without assigning a country from its address.</summary>
internal static class BlanketGoodsCertificate
{
    private static readonly Regex Company = CandidateLabels.Whole(CandidateLexicon.BlanketCompanyPattern);
    private static readonly Regex Dates = CandidateLabels.Whole(CandidateLexicon.BlanketCoveragePattern);
    private static readonly Regex Exclusions = new(CandidateLexicon.BlanketScopeExclusions, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Append (never renumber) reviewed-field targets to one physically reconstructed goods row with an explicit issuer and period.</summary>
    internal static CandidateProjection Extend(CandidateProjection prior, JsonElement fragments, CancellationToken ct, bool structured)
    {
        if (prior.ExtensionOmitted || fragments.GetArrayLength() != 1 || prior.Assertions.Any(a => CandidateMetadata.IsMetadata(a.Field))) return prior;
        var sets = prior.Assertions.Where(a => a.RowContext is not null).GroupBy(a => a.RowContext!).ToArray();
        if (sets.Length != 1 || sets[0].Key is not { Page: 1 } context || context.Geometry == structured) return prior;
        var parts = sets[0].Where(a => a.Field == CandidateFields.PartId).ToArray();
        if (parts.Length != 1 || parts[0].NormalizedValue is not { } part ||
            sets[0].Count(a => a.Field == CandidateFields.DeclaredOrigin && a.NormalizedValue is not null) != 1) return prior;
        var fragment = fragments[0];
        if (fragment.GetProperty(WireFields.Text).GetString() is not { Length: > 0 and <= Policy.MaxTranscriptLength } text ||
            Exclusions.IsMatch(text)) return prior;
        var lines = text.Split('\n').Select(s => s.Trim()).ToArray();
        if (lines.Any(l => l.Length > Policy.MaxOcrCandidateTableLine)) return prior;
        var signature = Unique(lines, CandidateLexicon.BlanketDesignation);
        var certifier = Unique(lines, CandidateLexicon.BlanketIssuerStart);
        var exporter = Unique(lines, CandidateLexicon.BlanketIssuerEnd, prefix: true);
        var importer = Unique(lines, CandidateLexicon.BlanketImporterStart);
        var goods = Unique(lines, CandidateLexicon.BlanketGoods);
        if (!(0 <= signature && signature < certifier && certifier < exporter && exporter < importer && importer < goods)) return prior;
        var roleQuote = structured ? BlanketTablePreamble.Pair(lines, signature, certifier, CandidateLexicon.BlanketRoleLabel, CandidateLexicon.BlanketRole) : null;
        if (structured)
        {
            if (roleQuote is null || BlanketTablePreamble.Pair(lines, signature, certifier, CandidateLexicon.BlanketTypeLabel,
                CandidateLexicon.BlanketTypeLine) is null || !BlanketTablePreamble.HasSingleGoodsRow(lines, goods, context)) return prior;
        }
        else
        {
            if (Unique(lines, CandidateLexicon.BlanketTypeLine) < 0 || Unique(lines, CandidateLexicon.BlanketRole) < 0 ||
                OcrGeometryLines.Read(fragment, ct) is not { } visual) return prior;
            roleQuote = lines[Unique(lines, CandidateLexicon.BlanketRole)];
            var bands = visual.Lines.Where(l => string.Join(' ', l.Words.Select(w => w.Text)) == CandidateLexicon.BlanketGoods).ToArray();
            if (bands.Length != 1 || context.HeaderLine <= bands[0].Number || context.HeaderLine - bands[0].Number > 5) return prior;
        }
        if (lines.Skip(goods + 1).Count(l => l.Contains(part, StringComparison.OrdinalIgnoreCase)) != 1) return prior;
        var companies = lines[(certifier + 1)..exporter].Select(l => Company.Match(l)).Where(m => m.Success).ToArray();
        var ranges = lines[(importer + 1)..goods].Select(l => Dates.Match(l)).Where(m => m.Success).ToArray();
        if (companies.Length != 1 || ranges.Length != 1) return prior;
        var issuer = companies[0].Groups[1].Value;
        var range = ranges[0];
        var start = range.Groups[1].Value;
        var end = range.Groups[2].Value;
        var startIndex = Unique(lines, CandidateLexicon.BlanketFrom, prefix: true);
        var producer = lines[exporter][CandidateLexicon.BlanketIssuerEnd.Length..];
        if (issuer.Length is 0 or > Policy.MaxCandidateValue || !producer.StartsWith(issuer, StringComparison.OrdinalIgnoreCase) ||
            producer.Length <= issuer.Length || producer[issuer.Length] is not (',' or ')')) return prior;
        var endIndex = Unique(lines, CandidateLexicon.BlanketTo, prefix: true);
        // Cite the original line or leading Markdown pair, not its whitespace-normalized equivalent.
        string? Endpoint(int index, string label, string value) => structured
            ? BlanketTablePreamble.Pair(lines, signature, certifier, label.TrimEnd(), label + value)
            : index >= 0 && lines[index] == label + value ? lines[index] : null;
        var fromQuote = Endpoint(startIndex, CandidateLexicon.BlanketFrom, start);
        var toQuote = Endpoint(endIndex, CandidateLexicon.BlanketTo, end);
        if (fromQuote is null || toQuote is null || structured &&
            (!BlanketTablePreamble.NamesIssuer(lines, fromQuote, CandidateLexicon.BlanketExporter, issuer) ||
             !BlanketTablePreamble.NamesIssuer(lines, toQuote, CandidateLexicon.BlanketProducer, issuer))) return prior;
        var locator = new CandidateLocator(Wire.Page, Page: context.Page);
        // Keep every claim on the verified goods row, but cite only its original metadata line(s).
        CandidateAssertion Claim(string field, string value, params string[] quotes) =>
            CandidateValues.Create(field, value, quotes.Select(q => new CandidateEvidence(locator, q)).ToArray()) with { RowContext = context };
        var extra = new CandidateProjectionBuffer();
        extra.Add([Claim(CandidateFields.DocumentType, CandidateLexicon.BlanketTypeLiteral, lines[signature], lines[goods]),
            Claim(CandidateFields.Supplier, issuer, companies[0].Value, lines[exporter], roleQuote),
            Claim(CandidateFields.ValidFrom, start, range.Value, fromQuote),
            Claim(CandidateFields.ValidTo, end, range.Value, toQuote)]);
        var merged = new CandidateProjectionBuffer();
        merged.Add(prior.Assertions);
        return merged.TryAppend(extra) ? prior with { Assertions = merged.Assertions } : prior with { ExtensionOmitted = true };
    }

    /// <summary>Return the position of a unique literal marker or -1 for missing and ambiguous matches.</summary>
    private static int Unique(string[] lines, string marker, bool prefix = false)
    {
        int found = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            if (!(prefix ? lines[i].StartsWith(marker, StringComparison.OrdinalIgnoreCase) :
                lines[i].Equals(marker, StringComparison.OrdinalIgnoreCase))) continue;
            if (found >= 0) return -1;
            found = i;
        }
        return found;
    }
}
