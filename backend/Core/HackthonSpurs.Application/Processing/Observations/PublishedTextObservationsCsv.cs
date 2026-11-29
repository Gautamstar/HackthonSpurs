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
        if (cells.Any(cell => cell.Locator.Row > rowCount || cell.Locator.Column > Policy.MaxCsvCells))
            throw new FormatException();
        foreach (var item in blank.EnumerateArray())
        {
            int row = item.GetProperty(WireFields.Row).GetInt32(), column = item.GetProperty(WireFields.Column).GetInt32();
            if (item.GetProperty(WireFields.Kind).GetString() != Wire.CsvCell || row < 1 || row > rowCount ||
                column < 1 || column > Policy.MaxCsvCells) throw new FormatException();
            cells.Add(new(new(Wire.CsvCell, Row: row, Column: column), string.Empty));
        }
    }

    /// <summary>Append source rows without borrowing fields across independent header sections.</summary>
    internal static void Read(List<ObservationEvidence> cells, List<ObservationRow> rows, HashSet<string> issues,
        CancellationToken ct, bool native)
    {
        HeaderBands? layout = null;
        TabularObservationTable? namedTable = null;
        int last = 0;
        foreach (var group in cells.GroupBy(cell => cell.Locator.Row!.Value).OrderBy(group => group.Key))
        {
            ct.ThrowIfCancellationRequested();
            var row = new ObservationLocator(Wire.CsvCell, Row: group.Key);
            if (last > 0 && group.Key != last + 1) namedTable = null;
            last = group.Key;
            var current = group.OrderBy(item => item.Locator.Column).ToArray();
            if (current.Select(item => item.Locator.Column).Distinct().Count() != current.Length)
            {
                issues.Add(ObservationWire.MixedHeader);
                layout = null;
                namedTable = null;
                PublishedTextObservations.Add(rows, issues, row, Raw(current));
            }
            else if (native && TabularObservationTable.From(current, workbook: false) is { } namedHeader)
            {
                namedTable = namedHeader;
                layout = null;
                PublishedTextObservations.Add(rows, issues, row, Raw(current), header: true);
            }
            else if (PublishedTextObservationsTranscript.IsHeader(current))
            {
                namedTable = null;
                var candidate = new HeaderBands(current);
                layout = candidate.HasTyped ? candidate : null;
                if (layout is null || candidate.Ambiguous) issues.Add(ObservationWire.MixedHeader);
                PublishedTextObservations.Add(rows, issues, row, Raw(current), header: true);
            }
            else if (current.All(item => string.IsNullOrWhiteSpace(item.Excerpt)))
            {
                namedTable = null;
                // An explicit blank record can separate tables. An unresolved value within a record cannot.
                layout = null;
                PublishedTextObservations.Add(rows, issues, row, Raw(current));
            }
            else if (namedTable?.Read(PublishedTextObservations.Key(row), row, current) is { } namedRow)
            {
                if (rows.Count >= Policy.MaxCandidateAssertions) throw new CandidateProjectionLimitException();
                issues.UnionWith(namedRow.Issues);
                rows.Add(namedRow);
            }
            else if (layout is null)
            {
                namedTable = null;
                PublishedTextObservations.Add(rows, issues, row, Raw(current));
            }
            else
                layout.Append(row, current, rows, issues);
        }
    }

    /// <summary>Keep exact source values and empty coordinates for cells without a defensible interpretation.</summary>
    private static ObservationField[] Raw(IEnumerable<ObservationEvidence> cells) => cells
        .Select(item => PublishedTextObservationFields.Raw(item.Locator, item.Excerpt)).ToArray();

    /// <summary>Track contiguous populated headers and the subset that is independently anchored.</summary>
    /// <param name="header">Coordinate-ordered cells from an explicitly recognized header record.</param>
    private sealed class HeaderBands
    {
        private readonly Dictionary<int, int> columns = [];
        private readonly Dictionary<int, ObservationEvidence[]> headings = [];
        internal bool HasTyped => headings.Values.Any(values => values.Length > 0);
        internal bool Ambiguous { get; private set; }

        /// <summary>Index only contiguous nonblank sections in header; recognize each section independently.</summary>
        internal HeaderBands(ObservationEvidence[] header)
        {
            int offset = 0;
            while (offset < header.Length)
            {
                if (string.IsNullOrWhiteSpace(header[offset].Excerpt)) { offset++; continue; }
                int end = offset + 1;
                while (end < header.Length && header[end].Locator.Column == header[end - 1].Locator.Column + 1 &&
                    !string.IsNullOrWhiteSpace(header[end].Excerpt)) end++;
                int start = header[offset].Locator.Column!.Value;
                var band = header[offset..end];
                foreach (var cell in band) columns.Add(cell.Locator.Column!.Value, start);
                var anchorAliases = band.Select(item => PublishedTextObservationFields.Heading(item.Excerpt).Field)
                    .Where(OcrTableCandidates.IsAnchor);
                bool uncertain = band.Length > Policy.MaxCandidateHeadingColumns ||
                    anchorAliases.GroupBy(field => field).Any(group => group.Count() > 1);
                Ambiguous |= uncertain;
                headings.Add(start, !uncertain && PublishedTextObservationsTranscript.IsHeader(band) ? band : []);
                offset = end;
            }
        }

        /// <summary>Publish actual cells by their own section; raw gaps and neighboring content never establish a join.</summary>
        internal void Append(ObservationLocator row, ObservationEvidence[] current, List<ObservationRow> rows,
            HashSet<string> issues)
        {
            var groups = current.GroupBy(item =>
            {
                var column = item.Locator.Column!.Value;
                return columns.GetValueOrDefault(column, -column);
            }).ToArray();
            var useColumn = headings.Count > 1 || groups.Length > 1;
            foreach (var group in groups)
            {
                var locator = useColumn ? row with { Column = Math.Abs(group.Key) } : row;
                if (headings.TryGetValue(group.Key, out var band) && band.Length > 0 &&
                    group.Any(item => !string.IsNullOrWhiteSpace(item.Excerpt)))
                {
                    var values = group.ToDictionary(item => item.Locator.Column!.Value);
                    var fields = PublishedTextObservationFields.Table(band,
                        band.Select(heading => values.GetValueOrDefault(heading.Locator.Column!.Value)).ToArray());
                    PublishedTextObservations.Add(rows, issues, locator, fields, table: true);
                }
                else
                    PublishedTextObservations.Add(rows, issues, locator, Raw(group));
            }
        }
    }
}
