using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Read exact transcript lines and explicitly delimited tables without treating nearby text as a record.</summary>
internal static class PublishedTextObservationsTranscript
{
    /// <summary>Append rows for the transcript in locator's single physical fragment.</summary>
    internal static void Read(ObservationLocator locator, string text,
        List<ObservationRow> rows, HashSet<string> issues, CancellationToken ct)
    {
        var legacy = new OcrTableCandidates(new(Wire.Page, Page: locator.Page), locator.Fragment!.Value, structuredTables: true);
        ObservationEvidence[] headers = [];
        char delimiter = default;
        bool title = locator.Page == 1 && locator.Fragment == 1;
        int number = 0;
        using var source = new StringReader(text);
        while (source.ReadLine() is { } line)
        {
            ct.ThrowIfCancellationRequested();
            var location = locator with { Line = ++number };
            var consumed = legacy.ReadLine(line, number, out var legacyFields);
            if (Split(line, location, out var separator, out var parts))
            {
                if (IsHeader(parts))
                {
                    (headers, delimiter) = (parts, separator);
                    PublishedTextObservations.Add(rows, issues, location,
                        parts.Select(part => PublishedTextObservationFields.Raw(part.Locator, part.Excerpt)).ToArray(), header: true);
                    title = false;
                    continue;
                }
                if (headers.Length > 0 && delimiter == separator && headers.Length == parts.Length &&
                    parts.All(part => !OcrTableCandidates.IsNonRecord(part.Excerpt)))
                {
                    if (!parts.All(part => part.Excerpt.Trim(':') is { Length: >= 3 } rule && rule.All(c => c == '-')))
                    {
                        var fields = PublishedTextObservationFields.Table(headers, parts);
                        PublishedTextObservations.Add(rows, issues, location, fields, table: true);
                        if (!fields.Any(field => OcrTableCandidates.IsAnchor(field.Field) && field.Status == CandidateLexicon.Candidate))
                            headers = [];
                    }
                    continue;
                }
            }
            headers = [];
            if (legacyFields.Count > 0)
            {
                var fields = legacyFields.Select(field => PublishedTextObservationFields.Field(field,
                    field.Evidence.Select((evidence, index) => new ObservationEvidence(
                        index == 1 && field.RowContext is { } context ? location with { Line = context.HeaderLine } : location,
                        evidence.Excerpt)).ToArray())).ToArray();
                PublishedTextObservations.Add(rows, issues, location, fields, table: true);
            }
            else if (!string.IsNullOrWhiteSpace(line))
            {
                var fields = consumed && legacy.HeaderLine == number ? [] : Fields(location, line, title);
                if (fields.Count == 0) fields = [PublishedTextObservationFields.Raw(location, line)];
                PublishedTextObservations.Add(rows, issues, location, fields, header: consumed && legacy.HeaderLine == number);
            }
            if (!string.IsNullOrWhiteSpace(line)) title = false;
        }
    }

    /// <summary>Map legacy recognized assignments plus exact new aliases and explicitly labelled metadata at a single source band.</summary>
    internal static IReadOnlyList<ObservationField> Fields(ObservationLocator location, string text, bool title)
    {
        var page = new CandidateLocator(Wire.Page, Page: location.Page);
        if (text.Length > Policy.MaxOcrCandidateTableLine)
            return [PublishedTextObservationFields.Raw(location, text)];
        var assertions = OcrCandidateRules.ReadLine(page, text).Where(field => field.Field != CandidateLexicon.Address).ToList();
        var matched = assertions.SelectMany(field => field.Evidence.Select(e => (field.Field, e.Excerpt)))
            .GroupBy(e => e).ToDictionary(group => group.Key, group => group.Count());
        List<ObservationField> raw = [];
        foreach (string source in text.Split(';', '|', '\t'))
        {
            var segment = source.Trim();
            if (segment.Length == 0) continue;
            int separator = segment.AsSpan().IndexOfAny(':', '=');
            var heading = separator > 0 ? PublishedTextObservationFields.Heading(segment[..separator]) : default;
            var literal = separator > 0 ? segment[(separator + 1)..].TrimStart() : string.Empty;
            if (heading.Field is not { } field || literal.Length is 0 or > Policy.MaxCandidateValue ||
                literal.Any(char.IsControl))
            {
                if (!matched.Keys.Any(e => segment.StartsWith(e.Excerpt, StringComparison.Ordinal)))
                    raw.Add(PublishedTextObservationFields.Raw(location, source));
                continue;
            }
            if (matched.TryGetValue((field, segment), out int count) && count > 0)
            {
                matched[(field, segment)] = count - 1;
                continue;
            }
            if (assertions.Any(existing => existing.Field == field && existing.Evidence.Any(e =>
                segment.StartsWith(e.Excerpt, StringComparison.Ordinal) && segment.Length > e.Excerpt.Length))) continue;
            var assertion = PublishedTextObservationFields.Parse(field, literal, heading.Unit is { } unit ? [unit] : []);
            assertions.Add(assertion with { Evidence = [new(page, segment)] });
        }

        var titleText = text.Trim();
        if (title && assertions.Count == 0 && titleText.Length is > 0 and <= Policy.MaxCandidateHeading &&
            (CandidateMetadata.IsHistoricalTitle(titleText) || CandidateMetadata.CertificateTitleValue(titleText) is not null))
        {
            assertions.Add(CandidateValues.Create(CandidateFields.DocumentType, titleText, [new(page, text)]));
            raw.Clear();
        }
        CandidateConflicts.Mark(assertions);
        return assertions.Select(assertion => PublishedTextObservationFields.Field(assertion, assertion.Evidence
            .Select(evidence => new ObservationEvidence(location, evidence.Excerpt)).ToArray())).Concat(raw).ToArray();
    }

    /// <summary>Require a distinct second known field and an explicit identity heading in this observed band.</summary>
    internal static bool IsHeader(IReadOnlyList<ObservationEvidence> cells)
    {
        string[] recognized = cells.Select(cell => PublishedTextObservationFields.Heading(cell.Excerpt).Field)
            .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        return recognized.Length >= 2 && recognized.Any(OcrTableCandidates.IsAnchor);
    }

    /// <summary>Split exact pipe or tab columns when only one delimiter and a bounded column count are observed.</summary>
    private static bool Split(string line, ObservationLocator location, out char separator, out ObservationEvidence[] parts)
    {
        parts = [];
        separator = default;
        if (line.Length is 0 or > Policy.MaxOcrCandidateTableLine) return false;
        bool pipe = line.Contains('|'), tab = line.Contains('\t');
        if (pipe == tab) return false;
        separator = pipe ? '|' : '\t';
        var content = pipe ? line.Trim() : line;
        if (pipe && content is ['|', .., '|'] && content.Length > 1) content = content[1..^1];
        var columns = content.Split(separator, Policy.MaxOcrCandidateTableColumns + 1).Select(col => col.Trim()).ToArray();
        if (columns.Length is < 2 or > Policy.MaxOcrCandidateTableColumns ||
            columns.Any(col => col.Length > Policy.MaxCandidateValue || col.Any(char.IsControl))) return false;
        parts = columns.Select(col => new ObservationEvidence(location, col)).ToArray();
        return true;
    }
}
