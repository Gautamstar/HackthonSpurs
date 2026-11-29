using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Recover missing printed BOM components from a single independently transcribed pipe table.</summary>
internal static class PrintedBomTranscript
{
    private const int ComponentColumns = 5;

    /// <summary>Append missing rows after ordinary observations without replacing any generic rows already bound to exact lines.</summary>
    internal static void Read(string text, List<ObservationRow> rows, CancellationToken ct)
    {
        var occupied = rows.Where(row => row.Kind == ObservationWire.Material).Select(row => row.Locator).ToHashSet();
        foreach (var row in CompleteRows(text, ct))
        {
            var (source, headings, cells) = CellsAt(row);
            PublishedPrintedBomObservations.Publish(rows, source, headings, cells, occupied);
        }
    }

    /// <summary>Enumerate only consecutive, complete rows under one exact printed heading and Markdown ruler.</summary>
    internal static IEnumerable<PrintedBomTranscriptRow> CompleteRows(string text, CancellationToken ct)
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
            if (Cells(original) is not { } headers || !PublishedPrintedBomObservations.IsHeader(headers)) yield break;
            if (reader.ReadLine() is not { } rule || Cells(rule) is not { } ruler || ruler.Length != headers.Length ||
                ruler.Any(item => item.Trim(':') is not { Length: >= 3 } dashes || dashes.Any(dash => dash != '-'))) yield break;
            foreach (var row in ReadRows(reader, original, headers, line, ct)) yield return row;
            yield break;
        }
    }

    /// <summary>Map one printed heading and row's original coordinates to their independently cited component cells.</summary>
    internal static (ObservationLocator Source, ObservationEvidence[] Headers, IReadOnlyList<ObservationEvidence>[] Cells) CellsAt(
        PrintedBomTranscriptRow row)
    {
        var source = new ObservationLocator(Wire.Page, Page: 1, Fragment: 1, Line: row.RowLine);
        var heading = row.Headers.Take(ComponentColumns).Select(value => new ObservationEvidence(
            source with { Line = row.HeaderLine }, value)).ToArray();
        var cells = row.Values.Take(ComponentColumns).Select(value =>
            (IReadOnlyList<ObservationEvidence>)new[] { new ObservationEvidence(source, value) }).ToArray();
        return (source, heading, cells);
    }

    /// <summary>Read one consecutive bounded table, accepting only its own cells at known physical line coordinates.</summary>
    private static IEnumerable<PrintedBomTranscriptRow> ReadRows(StringReader reader, string headerText, string[] headers,
        int headerLine, CancellationToken ct)
    {
        int line = headerLine + 1;
        while (reader.ReadLine() is { } original)
        {
            ct.ThrowIfCancellationRequested();
            line++;
            if (Cells(original) is not { } values || values.Length != headers.Length || values[0].Length == 0) yield break;
            if (values.Take(ComponentColumns).Any(string.IsNullOrWhiteSpace)) continue;
            yield return new(headerLine, line, headerText, original, headers, values);
        }
    }

    /// <summary>Split only a complete Markdown pipe row, preserving literal cells and rejecting clipped or over-budget input.</summary>
    private static string[]? Cells(string original)
    {
        if (original.Length > Policy.MaxOcrCandidateTableLine ||
            original.Trim() is not ['|', .., '|'] cells || cells.Length < 3) return null;
        var values = cells[1..^1].Split('|', Policy.MaxOcrCandidateTableColumns + 1).Select(value => value.Trim()).ToArray();
        return values.Length is >= ComponentColumns and <= Policy.MaxOcrCandidateTableColumns &&
            values.All(value => value.Length <= Policy.MaxCandidateValue && !value.Any(char.IsControl)) ? values : null;
    }
}
