using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Recover visual bands from true OCR word boxes, preserving that coordinate space separately from text lines.</summary>
internal static class PublishedTextObservationsGeometry
{
    /// <summary>Use exactly one fragment's observed geometry and retain any independently recorded unmatched transcript.</summary>
    internal static bool Read(JsonElement fragment, ObservationLocator locator, string text,
        List<ObservationRow> rows, HashSet<string> issues, CancellationToken ct)
    {
        (List<OcrGeometryLine> Lines, double Height)? layout;
        try { layout = OcrGeometryLines.Read(fragment, ct); }
        catch (CandidateProjectionLimitException)
        {
            issues.Add(ObservationWire.Limit);
            return false;
        }
        if (layout is not { } geometry) return false;
        var used = VisualRows(locator, rows, issues, geometry, ct);
        FallbackTranscript(locator, rows, issues, text, used, ct);
        return true;
    }

    /// <summary>Map visual lines by exact observed heading starts; never bridge an unrelated line, gap or page.</summary>
    private static Dictionary<string, int> VisualRows(ObservationLocator locator, List<ObservationRow> rows,
        HashSet<string> issues, (List<OcrGeometryLine> Lines, double Height) layout, CancellationToken ct)
    {
        Dictionary<string, int> visual = new(StringComparer.Ordinal);
        ObservationEvidence[] headers = [];
        OcrGeometryColumn[] columns = [];
        double previous = 0;
        bool title = locator.Page == 1 && locator.Fragment == 1;
        foreach (var line in layout.Lines)
        {
            ct.ThrowIfCancellationRequested();
            var location = locator with { Row = line.Number };
            var text = string.Join(' ', line.Words.Select(word => word.Text));
            visual[text] = visual.GetValueOrDefault(text) + 1;
            var headingParts = OcrGeometryColumns.HeaderCells(line, layout.Height);
            var sources = headingParts.Select(cell => new ObservationEvidence(location, cell.Text)).ToArray();
            if (headingParts.Count is >= 2 and <= Policy.MaxOcrCandidateTableColumns &&
                PublishedTextObservationsTranscript.IsHeader(sources))
            {
                headers = sources;
                columns = headingParts.Select(cell => new OcrGeometryColumn(cell.X,
                    PublishedTextObservationFields.Heading(cell.Text).Field, [cell.Text], GeometryAlias: false)).ToArray();
                PublishedTextObservations.Add(rows, issues, location,
                    sources.Select(source => PublishedTextObservationFields.Raw(source.Locator, source.Excerpt)).ToArray(), header: true);
            }
            else if (columns.Length > 0 && line.CenterY - previous <= layout.Height * Policy.MaxOcrGeometryRowGapHeights &&
                OcrGeometryColumns.Align(line, columns, layout.Height) is { } values &&
                values.OfType<string>().All(value => !OcrTableCandidates.IsNonRecord(value)))
            {
                var fields = PublishedTextObservationFields.Table(headers, values
                    .Select(value => value is null ? null : new ObservationEvidence(location, value)).ToArray());
                PublishedTextObservations.Add(rows, issues, location, fields, table: true);
                if (!fields.Any(field => OcrTableCandidates.IsAnchor(field.Field) && field.Status == CandidateLexicon.Candidate))
                    columns = [];
            }
            else
            {
                // A failed visual alignment is never repaired by borrowing a previous identity or column value.
                if (columns.Length > 0) issues.Add(ObservationWire.PossibleCrop);
                columns = [];
                PublishedTextObservations.Add(rows, issues, location,
                    PublishedTextObservationsTranscript.Fields(location, text, title));
            }
            title = false;
            previous = line.CenterY;
        }
        return visual;
    }

    /// <summary>Keep transcript-only lines as raw evidence when there is no exact unused visual counterpart.</summary>
    private static void FallbackTranscript(ObservationLocator locator, List<ObservationRow> rows, HashSet<string> issues,
        string text, Dictionary<string, int> visual, CancellationToken ct)
    {
        using var source = new StringReader(text);
        int number = 0;
        while (source.ReadLine() is { } line)
        {
            ct.ThrowIfCancellationRequested();
            number++;
            var canonical = string.Join(' ', line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (canonical.Length == 0) continue;
            if (visual.TryGetValue(canonical, out int remaining) && remaining > 0)
            {
                visual[canonical] = remaining - 1;
                continue;
            }
            var location = locator with { Line = number };
            PublishedTextObservations.Add(rows, issues, location, [PublishedTextObservationFields.Raw(location, line)]);
        }
    }
}
