using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Read exact single-cell values from visible sheets in the bounded native publication contract.</summary>
internal static class WorkbookPublishedCells
{
    private static readonly Regex Address = new(CandidateLexicon.CellAddress, RegexOptions.NonBacktracking);
    private static readonly Regex Number = new(WorkbookFormat.NumberPattern, RegexOptions.NonBacktracking);

    /// <summary>Decode the published scalars, optionally keeping unusable formula/error cells as located row signals.</summary>
    internal static Dictionary<string, List<WorkbookCandidateCell>> Read(JsonElement root, JsonElement fragments,
        CancellationToken ct, bool retainUnusable = false)
    {
        var sheets = new Dictionary<string, List<WorkbookCandidateCell>>(StringComparer.Ordinal);
        int observed = fragments.GetArrayLength();
        foreach (var sheet in root.GetProperty(CandidateLexicon.Workbook).GetProperty(WorkbookFormat.Sheets).EnumerateArray())
            if (sheet.GetProperty(CandidateLexicon.Visibility).GetString() == WorkbookFormat.Visible &&
                sheet.GetProperty(WorkbookFormat.Name).GetString() is { Length: > 0 and <= Policy.MaxWorkbookSheetName } name)
            {
                List<WorkbookCandidateCell> cells = [];
                if (retainUnusable && sheet.TryGetProperty(WorkbookFormat.NonValueCells, out var emptyCells))
                {
                    observed += emptyCells.GetArrayLength();
                    if (observed > Policy.MaxWorkbookCells) throw new ArgumentException();
                    ReadFormulaAbsences(name, emptyCells, cells, ct);
                }
                sheets.Add(name, cells);
            }
        foreach (var fragment in fragments.EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            if (fragment.GetProperty(WireFields.Method).GetString() != Wire.Native) continue;
            var locator = fragment.GetProperty(WireFields.Locator);
            if (locator.GetProperty(WireFields.Kind).GetString() == Wire.Cells &&
                locator.GetProperty(Wire.Sheet).GetString() is { } sheet && sheets.TryGetValue(sheet, out var cells) &&
                ReadCell(fragment, locator, sheet, retainUnusable) is { } cell)
                cells.Add(cell);
        }
        return sheets;
    }

    /// <summary>Retain explicit formula locations with no value while ignoring formatting-only blank cells.</summary>
    private static void ReadFormulaAbsences(string sheet, JsonElement emptyCells, List<WorkbookCandidateCell> cells,
        CancellationToken ct)
    {
        foreach (var empty in emptyCells.EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            var state = empty.GetProperty(WorkbookFormat.State).GetString();
            var address = empty.GetProperty(CandidateLexicon.Address).GetString();
            if (state is (WorkbookFormat.FormulaUnavailable or WorkbookFormat.FormulaCachedEmptyText) &&
                Coordinates(address) is { } position)
                cells.Add(new(position.Row, position.Column, string.Empty, state,
                    new(new(Wire.Cells, Sheet: sheet, Range: address), string.Empty)));
        }
    }

    /// <summary>Read a stored scalar and exact provenance, rejecting invalid address, kind or numeric syntax.</summary>
    private static WorkbookCandidateCell? ReadCell(JsonElement fragment, JsonElement locator, string sheet, bool retainUnusable)
    {
        var raw = fragment.GetProperty(WireFields.Text).GetString();
        var address = locator.GetProperty(CandidateLexicon.Range).GetString();
        var metadata = fragment.GetProperty(CandidateLexicon.CellMetadata);
        var kind = metadata.GetProperty(WireFields.Kind).GetString();
        var source = metadata.GetProperty(CandidateLexicon.Source).GetString();
        if (raw is not { Length: > 0 and <= Policy.MaxWorkbookCellText } || string.IsNullOrWhiteSpace(raw) ||
            (kind is not (WorkbookFormat.Text or WorkbookFormat.Number or WorkbookFormat.Date) &&
                (!retainUnusable || kind is not (WorkbookFormat.Error or WorkbookFormat.Boolean))) ||
            source is not (WorkbookFormat.Literal or WorkbookFormat.FormulaCache) ||
            (kind == WorkbookFormat.Number && !Number.IsMatch(raw)) || Coordinates(address) is not { } position) return null;

        return new(position.Row, position.Column, raw, kind, new(new(Wire.Cells, Sheet: sheet, Range: address), raw, source));
    }

    /// <summary>Return a one-based row and column for an actual native single-cell address in XLSX grid bounds.</summary>
    internal static (int Row, int Column)? Coordinates(string? address)
    {
        if (address is null) return null;
        var match = Address.Match(address);
        if (!match.Success) return null;
        int column = 0;
        foreach (char character in match.Groups[1].ValueSpan) column = column * 26 + character - 'A' + 1;
        var row = int.Parse(match.Groups[2].ValueSpan, CultureInfo.InvariantCulture);
        return column > Policy.MaxWorkbookColumns || row > Policy.MaxWorkbookRows ? null : (row, column);
    }
}
