using System.Globalization;
using System.Text.Json;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Group native cells by physical row, preserving printed scope, unknown columns and incomplete data.</summary>
internal static class WorkbookObservations
{
    /// <summary>Append rows from visible source sheets and disclose skipped hidden sheets and unreadable cells.</summary>
    internal static void Read(Guid id, JsonElement root, List<ObservationRow> rows, HashSet<string> issues, CancellationToken ct)
    {
        var fragments = root.GetProperty(WireFields.Fragments);
        var sheets = WorkbookPublishedCells.Read(root, fragments, ct, retainUnusable: true);
        var fieldBudget = Policy.MaxWorkbookCells * 3;
        if (sheets.Values.Sum(c => c.Count(c => c.Text.Length > 0)) != fragments.GetArrayLength()) issues.Add(ObservationWire.UnmappedFields);
        if (root.GetProperty(CandidateLexicon.Workbook).GetProperty(WorkbookFormat.Sheets).GetArrayLength() != sheets.Count)
            issues.Add(ObservationWire.Hidden);
        foreach (var (sheet, cells) in sheets)
        {
            ct.ThrowIfCancellationRequested();
            if (cells.GroupBy(c => (c.Row, c.Column)).Any(g => g.Count() != 1)) throw new FormatException();
            var bom = ValueTrackerBomTables.Find(id, sheet, cells, ct);
            var inputs = bom?.Rows.Select(r => r[0].Row).ToHashSet() ?? [];
            var contextRows = bom?.BasisNotes.Select(c => c.Row).ToHashSet() ?? [];
            var scope = bom is null ? [] : ScopeFields(bom, cells);
            var groups = cells.GroupBy(c => c.Row).OrderBy(g => g.Key);
            WorkbookObservationBands? bands = null;
            TabularObservationTable? namedTable = null;
            var last = 0;
            foreach (var g in groups)
            {
                ct.ThrowIfCancellationRequested();
                if (bom is null && last != 0 && g.Key != last + 1)
                {
                    bands = null;
                    namedTable = null;
                }
                last = g.Key;
                var physical = g.OrderBy(c => c.Column).ToArray();
                var key = string.Concat(sheet, '/', g.Key.ToString(CultureInfo.InvariantCulture));
                var location = ObservationCells.Evidence(physical[0]).Locator;
                var evidence = namedTable is not null || bom is null && physical.Length >= 3
                    ? physical.Select(ObservationCells.Evidence).ToArray() : [];
                if (bom is null && TabularObservationTable.From(evidence, workbook: true) is { } namedHeader)
                {
                    namedTable = namedHeader;
                    bands = null;
                    rows.Add(new(key, ObservationWire.Header, null, null, location, physical.Select(ObservationCells.Raw).ToArray(), []));
                    continue;
                }
                if (WorkbookObservationBands.From(physical) is { } header)
                {
                    bands = header;
                    namedTable = null;
                    rows.Add(new(key, ObservationWire.Header, null, null, location, physical.Select(ObservationCells.Raw).ToArray(),
                        header.Ambiguous ? [ObservationWire.MixedHeader] : []));
                    continue;
                }
                if (namedTable is not null)
                {
                    var nativeNumbers = physical.Where(cell => cell.Kind == WorkbookFormat.Number).Select(cell => cell.Column).ToHashSet();
                    if (namedTable.Read(key, location, evidence, nativeNumbers) is { } namedRow)
                    {
                        if ((fieldBudget -= namedRow.Fields.Count) < 0) throw new CandidateProjectionLimitException();
                        rows.Add(namedRow);
                        continue;
                    }
                    namedTable = null;
                }
                var scoped = inputs.Contains(g.Key);
                if (bands is null || bom is not null && !scoped)
                {
                    bool knownContext = contextRows.Contains(g.Key);
                    rows.Add(new(key, knownContext ? ObservationWire.DocumentContext : ObservationWire.SourceRow, null, physical[0].Text,
                        location, physical.Select(Context).ToArray(), knownContext ? [] : [ObservationWire.RawOnly]));
                    continue;
                }
                var groupsInRow = bands.Groups(physical).ToArray();
                foreach (var (column, group, headings) in groupsInRow)
                {
                    var separate = bands.Multiple || groupsInRow.Length != 1 || column < 0;
                    var blockKey = separate ? string.Concat(key, '/', column.ToString(CultureInfo.InvariantCulture)) : key;
                    var fields = Fields(group, headings);
                    if (scoped && !separate) fields.AddRange(scope);
                    if ((fieldBudget -= fields.Count) < 0) throw new CandidateProjectionLimitException();
                    rows.Add(Row(blockKey, group, fields, headings, scoped && !separate ? sheet : null));
                }
            }
        }
    }

    /// <summary>Classify one contiguous data block; never classify a neighboring table from its row number.</summary>
    private static ObservationRow Row(string key, WorkbookCandidateCell[] physical, List<ObservationField> fields,
        Dictionary<int, WorkbookCandidateHeading> headings, string? scope)
    {
        var kind = fields.Any(f => f.Field == CandidateFields.DocumentType &&
            f.Normalized is ProductWire.OriginCertificate or ProductWire.SupplierDeclaration)
            ? ObservationWire.Declaration : scope is not null || (fields.Any(f => f.Field == CandidateFields.PartId && f.Normalized is not null)
                && headings.Values.Any(h => h.Field == CandidateFields.Quantity))
            ? ObservationWire.Material : ObservationWire.SourceRow;
        var label = fields.FirstOrDefault(f => f.Field == CandidateFields.PartId)?.Literal ?? physical[0].Text;
        var rowIssues = new List<string>();
        if (fields.Any(f => f.Status == ObservationWire.Missing)) rowIssues.Add(ObservationWire.MissingFields);
        if (fields.Any(f => f.Status == CandidateLexicon.Unresolved)) rowIssues.Add(ObservationWire.Uncertain);
        if (fields.Any(f => f.Field == ObservationWire.SourceText)) rowIssues.Add(ObservationWire.UnmappedFields);
        if (kind == ObservationWire.SourceRow) rowIssues.Add(ObservationWire.RawOnly);
        return new(key, kind, scope ?? (kind == ObservationWire.Declaration ? key : null),
            label, ObservationCells.Evidence(physical[0]).Locator, fields, rowIssues);
    }

    /// <summary>Map named columns, retain blanks and retain populated unrecognized columns at their original addresses.</summary>
    private static List<ObservationField> Fields(WorkbookCandidateCell[] row, Dictionary<int, WorkbookCandidateHeading> headings)
    {
        var values = row.ToDictionary(c => c.Column);
        var fields = new List<ObservationField>();
        var units = headings.Values.ToDictionary(h => h.Field);
        foreach (var (column, header) in headings)
        {
            var unit = CandidateValues.UnitField(header.Field) is { } name ? units.GetValueOrDefault(name) : null;
            fields.Add(ObservationCells.Interpret(header, values.GetValueOrDefault(column), unit,
                unit is null ? null : values.GetValueOrDefault(unit.Cell.Column)));
        }
        fields.AddRange(row.Where(c => !headings.ContainsKey(c.Column)).Select(ObservationCells.Raw));
        return fields;
    }

    /// <summary>Carry only a verified printed sheet scope into input rows with the exact supporting metadata cells.</summary>
    private static ObservationField[] ScopeFields(ValueTrackerBomSheet bom, List<WorkbookCandidateCell> cells)
    {
        var refs = bom.Scope.Source.Cells.ToHashSet();
        var source = cells.Where(c => refs.Contains(c.Evidence.Locator.Range!)).Select(ObservationCells.Evidence).ToArray();
        var drawing = source.Single(s => s.Excerpt.Split('|', StringSplitOptions.TrimEntries).Any(clause =>
            clause.StartsWith(ValueTrackerWorkbookText.BomDrawingPrefix, StringComparison.OrdinalIgnoreCase)));
        return [new(CandidateFields.ProductId, bom.Title.Text, bom.Scope.ProductKey, null,
            CandidateLexicon.Candidate, [ObservationCells.Evidence(bom.Title)]),
            new(TrackerWire.Revision, drawing.Excerpt,
                bom.Scope.Revision, null, CandidateLexicon.Candidate, source)];
    }

    /// <summary>Keep narrative metadata verbatim; normalize only an explicitly labelled, unambiguous basis date.</summary>
    private static ObservationField Context(WorkbookCandidateCell cell)
    {
        var raw = cell.Text;
        if (cell.Kind == WorkbookFormat.Text && raw.StartsWith(ObservationHeaders.BasisDatePrefix, StringComparison.OrdinalIgnoreCase))
        {
            var value = raw[ObservationHeaders.BasisDatePrefix.Length..].Trim();
            var valid = DateOnly.TryParseExact(value, ProductWire.IsoDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
            return new(ObservationWire.CostBasisDate, raw, valid ? value : null, null,
                valid ? CandidateLexicon.Candidate : CandidateLexicon.Unresolved, [ObservationCells.Evidence(cell)]);
        }
        return ObservationCells.Raw(cell);
    }
}
