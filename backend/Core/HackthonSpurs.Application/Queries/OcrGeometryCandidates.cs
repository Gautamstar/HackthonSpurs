using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Recover conservative physical OCR rows without rewriting the text or inventing visually missing fields.</summary>
internal static class OcrGeometryCandidates
{
    /// <summary>Append independently anchored visual rows from this one page fragment, under cancellation and output bounds.</summary>
    internal static IReadOnlyList<int> Read(CandidateProjectionBuffer destination, CandidateLocator locator, int fragmentOrdinal,
        IReadOnlyList<OcrGeometryLine> lines, double height, CancellationToken ct)
    {
        List<int> headers = [];
        OcrGeometryColumn[]? columns = null;
        int headerLine = 0;
        double previousY = 0;
        for (int index = 0; index < lines.Count; index++)
        {
            ct.ThrowIfCancellationRequested();
            var line = lines[index];
            if (OcrGeometryColumns.ReadHeader(lines, index, height, out var continued) is { } heading)
            {
                columns = heading;
                headerLine = line.Number;
                headers.Add(headerLine);
                index += continued;
                previousY = lines[index].CenterY;
                continue;
            }
            if (columns is null) continue;
            var gap = line.CenterY - previousY;
            double maxGap = headerLine == lines[index - 1].Number
                ? Policy.MaxOcrGeometryHeaderGapHeights : Policy.MaxOcrGeometryRowGapHeights;
            if (gap > maxGap * height || OcrGeometryColumns.Align(line, columns, height) is not { } values ||
                values.OfType<string>().Any(IsNonRecord))
            {
                columns = null;
                continue;
            }
            previousY = line.CenterY;

            var anchors = columns.Select((column, index) => (Column: column, Value: values[index]))
                .Where(item => OcrGeometryColumns.IsDataAnchor(item.Column, item.Value)).ToArray();
            var parts = anchors.Where(item => item.Column.Field == CandidateFields.PartId).Select(item => item.Value)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (parts.Length > 1) continue; // Two incompatible item/part aliases cannot establish one physical identity.
            var anchor = parts.FirstOrDefault() ?? anchors.FirstOrDefault().Value;
            if (anchor is null)
            {
                // Wrapped or blank-identity lines cannot acquire an anchor from the previous or next line.
                if (columns.Where((column, index) => OcrTableCandidates.IsAnchor(column.Field) &&
                    values[index] is not null).Any()) columns = null;
                continue;
            }

            var context = new CandidateRowContext(locator.Page!.Value, fragmentOrdinal, headerLine, line.Number, Geometry: true);
            List<CandidateAssertion> assertions = [];
            for (int column = 0; column < columns.Length; column++)
            {
                if (columns[column].Field is not { } field || values[column] is not { } raw) continue;
                if (columns[column].GeometryAlias && OcrTableCandidates.IsAnchor(field) &&
                    !OcrGeometryColumns.IsDataAnchor(columns[column], raw)) continue;
                List<CandidateEvidence> evidence = [new(locator, raw)];
                evidence.AddRange(columns[column].Heading.Select(excerpt => new CandidateEvidence(locator, excerpt)));
                if (raw != anchor) evidence.Add(new(locator, anchor));
                var assertion = CandidateValues.Create(field, raw, evidence) with { RowContext = context };
                assertions.Add(OcrGeometryColumns.HasExpectedPrecision(columns[column], raw) ? assertion :
                    assertion with { NormalizedValue = null, Status = CandidateLexicon.Unresolved });
            }
            CandidateConflicts.Mark(assertions);
            destination.Add(assertions);
        }
        return headers;
    }

    /// <summary>Reject explicit notes/totals even when a data-sized suffix follows the first source word.</summary>
    private static bool IsNonRecord(string cell)
    {
        int space = cell.IndexOf(' ');
        var first = (space < 0 ? cell : cell[..space]).TrimEnd(':');
        return OcrTableCandidates.IsNonRecord(cell) || OcrTableCandidates.IsNonRecord(first);
    }
}
