using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Recognize labeled business document headers, not materials, on a bounded single printed page.</summary>
internal static class PublishedDocumentHeaders
{
    private sealed class Profile(string type, string heading, string reference, string field)
    {
        internal readonly string Type = type, Field = field;
        internal readonly Regex Title = Pattern(heading), Reference = Pattern(reference);
    }

    private static readonly Profile[] Profiles =
    [
        new(PrintedRecord.InvoiceType, PrintedRecord.InvoiceHeading, PrintedRecord.InvoiceReference, PrintedRecord.InvoiceField),
        new(PrintedRecord.PackingType, PrintedRecord.PackingHeading, PrintedRecord.PackingReference, PrintedRecord.PackingField),
        new(PrintedRecord.PurchaseType, PrintedRecord.PurchaseHeading, PrintedRecord.PurchaseReference, PrintedRecord.PurchaseField),
        new(PrintedRecord.QuoteType, PrintedRecord.QuoteHeading, PrintedRecord.QuoteReference, PrintedRecord.QuoteField),
        new(PrintedRecord.MillType, PrintedRecord.MillHeading, PrintedRecord.MillReference, PrintedRecord.MillField),
        new(PrintedRecord.CalibrationType, PrintedRecord.CalibrationHeading, PrintedRecord.CalibrationReference, PrintedRecord.CalibrationField),
        new(PrintedRecord.ConformanceType, PrintedRecord.ConformanceHeading, PrintedRecord.ConformanceReference, PrintedRecord.ConformanceField),
        new(PrintedRecord.SpecType, PrintedRecord.SpecHeading, PrintedRecord.SpecReference, PrintedRecord.SpecField),
        new(PrintedRecord.ChangeType, PrintedRecord.ChangeHeading, PrintedRecord.ChangeReference, PrintedRecord.ChangeField),
        new(PrintedRecord.BomType, PrintedRecord.BomHeading, PrintedRecord.BomReference, PrintedRecord.BomField)
    ];
    private static readonly Regex DateLabel = Pattern(PrintedRecord.DatePattern);

    /// <summary>Compile only catalog-owned bounded line patterns with culture-independent comparisons.</summary>
    private static Regex Pattern(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(PrintedRecord.PatternTimeoutMs));

    /// <summary>Append a cited type plus a verified-format printed ID/date only if the earlier extraction had no business rows.</summary>
    internal static void Read(JsonElement publication, List<ObservationRow> rows, CancellationToken ct)
    {
        if (rows.Count == 0 || rows.Any(r => r.Kind != ObservationWire.Header && r.Kind != ObservationWire.DocumentContext &&
            r.Fields.Any(f => f.Field != ObservationWire.SourceText && f.Literal is not null))) return;
        var fragments = publication.GetProperty(WireFields.Fragments);
        if (fragments.GetArrayLength() != 1) return;
        var source = fragments[0];
        var locator = source.GetProperty(WireFields.Locator);
        if (locator.GetProperty(WireFields.Kind).GetString() != Wire.Page || locator.GetProperty(Wire.Page).GetInt32() != 1) return;
        List<(int N, string Text)> lines = [];
        using var input = new StringReader(source.GetProperty(WireFields.Text).GetString() ?? string.Empty);
        int physical = 0;
        while (lines.Count < PrintedRecord.LineBudget && input.ReadLine() is { } original)
        {
            ct.ThrowIfCancellationRequested();
            physical++;
            if (string.IsNullOrWhiteSpace(original)) continue;
            // Do not skip intervening over-budget content and join unrelated records.
            if (original.Length > Policy.MaxOcrCandidateTableLine) return;
            lines.Add((physical, original));
        }
        var heads = lines.Take(PrintedRecord.TitleBudget).SelectMany(line =>
            Profiles.Where(p => p.Title.IsMatch(line.Text.Trim())).Select(profile => (line, profile))).ToArray();
        if (heads.Length == 0 || heads.Select(h => h.profile.Type).Distinct().Count() != 1) return;
        var (heading, selected) = heads[0];
        // Metadata must be in this header, not an arbitrary purchase/reference ID later in the body.
        var header = lines.SkipWhile(x => x.N < heading.N).Take(PrintedRecord.TitleBudget).ToArray();
        var ids = Values(header, selected.Reference).Where(v => v.Value.Any(char.IsAsciiDigit) &&
            !DateOnly.TryParseExact(v.Value, PrintedRecord.IsoDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)).ToArray();
        if (ids.Select(v => v.Value).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1) return;
        var dates = Values(header, DateLabel).Where(v =>
            DateOnly.TryParseExact(v.Value, PrintedRecord.IsoDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)).ToArray();
        if (dates.Select(v => v.Value).Distinct().Count() > 1) dates = [];
        if (ids.Length == 0 && dates.Length == 0) return;
        var title = heading.Text.Trim();
        var loc = At(heading.N);
        List<ObservationField> fields = [new(CandidateFields.DocumentType, title, selected.Type, null,
            CandidateLexicon.Candidate, [new(loc, heading.Text)])];
        if (ids.Length > 0) fields.Add(Field(selected.Field, ids[0]));
        if (dates.Length > 0) fields.Add(Field(CandidateFields.DocumentDate, dates[0]));
        if (rows.Count >= Policy.MaxCandidateAssertions) throw new CandidateProjectionLimitException();
        rows.Add(new(PublishedTextObservations.Key(loc) + PrintedRecord.KeySuffix, ObservationWire.SourceRow, null,
            ids.Length > 0 ? ids[0].Value : title, loc, fields, []));
    }

    /// <summary>Return only a named capture printed on the same physical line as its explicit label.</summary>
    private static IEnumerable<(int N, string Text, string Value)> Values(IEnumerable<(int N, string Text)> lines, Regex label)
    {
        foreach (var line in lines)
        {
            var match = label.Match(line.Text.Trim());
            if (match.Success) yield return (line.N, line.Text, match.Groups[PrintedRecord.IdentifierCapture].Value);
        }
    }

    /// <summary>Build a candidate using only its own printed literal and original physical line.</summary>
    private static ObservationField Field(string field, (int N, string Text, string Value) item) =>
        new(field, item.Value, item.Value.ToUpperInvariant(), null, CandidateLexicon.Candidate, [new(At(item.N), item.Text)]);

    /// <summary>Locate a one-based text line in the verified single first-page fragment.</summary>
    private static ObservationLocator At(int line) => new(Wire.Page, Page: 1, Fragment: 1, Line: line);
}
