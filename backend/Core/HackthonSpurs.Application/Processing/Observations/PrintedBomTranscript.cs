using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Recover missing printed BOM components from a single independently transcribed pipe table.</summary>
internal static class PrintedBomTranscript
{
    /// <summary>Append missing rows after ordinary observations without replacing any generic rows already bound to exact lines.</summary>
    internal static void Read(string text, List<ObservationRow> rows, CancellationToken ct)
    {
        using var reader = new StringReader(text);
        int line = 0;
        bool section = false;
        string? original;
        while ((original = reader.ReadLine()) is not null)
        {
            ct.ThrowIfCancellationRequested();
            line++;
            if (!section) { section = PublishedPrintedBomObservations.IsSection(original); continue; }
            if (string.IsNullOrWhiteSpace(original)) continue;
            if (Cells(original) is not { } headers || !PublishedPrintedBomObservations.IsHeader(headers)) return;
            if (reader.ReadLine() is not { } rule || Cells(rule) is not { } ruler || ruler.Length != headers.Length ||
                ruler.Any(item => item.Trim(':') is not { Length: >= 3 } dashes || dashes.Any(dash => dash != '-'))) return;
            ReadRows(reader, rows, headers, line, ct);
            return;
        }
    }

    /// <summary>Read one consecutive bounded table, accepting only its own cells at known physical line coordinates.</summary>
    private static void ReadRows(StringReader reader, List<ObservationRow> rows, string[] headers, int line, CancellationToken ct)
    {
        const int fieldCount = 5;
        var source = new ObservationLocator(Wire.Page, Page: 1, Fragment: 1, Line: line);
        var heading = headers.Take(fieldCount).Select(value => new ObservationEvidence(source, value)).ToArray();
        var occupied = rows.Where(row => row.Kind == ObservationWire.Material).Select(row => row.Locator).ToHashSet();
        line++;
        while (reader.ReadLine() is { } original)
        {
            ct.ThrowIfCancellationRequested();
            var at = source with { Line = ++line };
            if (Cells(original) is not { } values || values.Length != headers.Length || values[0].Length == 0) break;
            if (values.Take(fieldCount).Any(string.IsNullOrWhiteSpace)) continue;
            var cells = values.Take(fieldCount).Select(value => (IReadOnlyList<ObservationEvidence>)new[]
            {
                new ObservationEvidence(at, value)
            }).ToArray();
            PublishedPrintedBomObservations.Publish(rows, at, heading, cells, occupied);
        }
    }

    /// <summary>Split only a complete Markdown pipe row, preserving literal cells and rejecting clipped or over-budget input.</summary>
    private static string[]? Cells(string original)
    {
        if (original.Length > Policy.MaxOcrCandidateTableLine ||
            original.Trim() is not ['|', .., '|'] cells || cells.Length < 3) return null;
        var values = cells[1..^1].Split('|', Policy.MaxOcrCandidateTableColumns + 1).Select(value => value.Trim()).ToArray();
        return values.Length is >= 5 and <= Policy.MaxOcrCandidateTableColumns &&
            values.All(value => value.Length <= Policy.MaxCandidateValue && !value.Any(char.IsControl)) ? values : null;
    }
}
