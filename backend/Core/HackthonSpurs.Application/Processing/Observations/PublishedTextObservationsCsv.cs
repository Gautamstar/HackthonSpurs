using HackthonSpurs.Resources;
using System.Text.Json;
using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Application.Processing;

/// <summary>Interpret native CSV cell fragments by their explicit source row and column, never from concatenated text.</summary>
internal static class PublishedTextObservationsCsv
{
    /// <summary>Read explicit empty coordinates from a native CSV publication, never inventing a zero or a row.</summary>
    internal static void IncludeBlanks(JsonElement root, List<ObservationEvidence> cells)
    {
        var info = root.GetProperty(ObservationWire.CsvInfo);
        var rowCount = info.GetProperty(ObservationWire.RowCount).GetInt32();
        var blank = info.GetProperty(ObservationWire.BlankCells);
        if (rowCount < 1 || rowCount > Policy.MaxCsvCells || blank.GetArrayLength() + cells.Count > Policy.MaxCsvCells)
            throw new CandidateProjectionLimitException();
        foreach (var item in blank.EnumerateArray())
        {
            int row = item.GetProperty(WireFields.Row).GetInt32(), column = item.GetProperty(WireFields.Column).GetInt32();
            if (item.GetProperty(WireFields.Kind).GetString() != Wire.CsvCell || row < 1 || row > rowCount ||
                column < 1 || column > Policy.MaxCsvCells) throw new FormatException();
            cells.Add(new(new(Wire.CsvCell, Row: row, Column: column), string.Empty));
        }
    }

    /// <summary>Append source rows, preserving exact headers, explicit empty fields and any unclassifiable structure.</summary>
    internal static void Read(List<ObservationEvidence> cells, List<ObservationRow> rows, HashSet<string> issues,
        CancellationToken ct)
    {
        ObservationEvidence[] headers = [];
        foreach (var group in cells.GroupBy(cell => cell.Locator.Row!.Value).OrderBy(group => group.Key))
        {
            ct.ThrowIfCancellationRequested();
            var row = new ObservationLocator(Wire.CsvCell, Row: group.Key);
            var current = group.OrderBy(item => item.Locator.Column).ToArray();
            var raw = current.Select(item => PublishedTextObservationFields.Raw(item.Locator, item.Excerpt)).ToArray();
            if (current.Select(item => item.Locator.Column).Distinct().Count() != current.Length)
            {
                issues.Add(ObservationWire.MixedHeader);
                headers = [];
                PublishedTextObservations.Add(rows, issues, row, raw);
                continue;
            }
            if (PublishedTextObservationsTranscript.IsHeader(current))
            {
                headers = current;
                PublishedTextObservations.Add(rows, issues, row, raw, header: true);
                continue;
            }
            if (headers.Length == 0)
            {
                PublishedTextObservations.Add(rows, issues, row, raw);
                continue;
            }
            var values = current.ToDictionary(item => item.Locator.Column!.Value);
            var known = headers.Select(header => header.Locator.Column!.Value).ToHashSet();
            var fields = PublishedTextObservationFields.Table(headers, headers
                .Select(header => values.GetValueOrDefault(header.Locator.Column!.Value)).ToArray()).Concat(
                current.Where(item => !known.Contains(item.Locator.Column!.Value))
                    .Select(item => PublishedTextObservationFields.Raw(item.Locator, item.Excerpt))).ToArray();
            PublishedTextObservations.Add(rows, issues, row, fields, table: true);
            if (!fields.Any(field => field.Field is CandidateFields.PartId or CandidateFields.ProductId &&
                field.Status == CandidateLexicon.Candidate)) headers = [];
        }
    }
}
