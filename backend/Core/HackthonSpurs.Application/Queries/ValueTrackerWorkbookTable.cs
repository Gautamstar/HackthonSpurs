using System.Globalization;
using System.Text.RegularExpressions;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Bound native table interpretation to one physical worksheet block and explicitly located values.</summary>
internal static class ValueTrackerWorkbookTable
{
    private static readonly Regex BasisNote = new(ValueTrackerWorkbookText.FinishedUnitNote,
        CandidateLabels.Matching | RegexOptions.NonBacktracking);

    /// <summary>Find contiguous, unambiguous headers using the supplied field vocabulary and required fields.</summary>
    internal static IEnumerable<ValueTrackerTableHeader> Headers(IEnumerable<WorkbookCandidateCell[]> rows,
        Func<string, (string? Field, string? Unit)> label, params string[] required)
    {
        foreach (var physical in rows)
        {
            var row = physical.Where(cell => cell.Kind is WorkbookFormat.Text or WorkbookFormat.Number).ToArray();
            for (int begin = 0; begin < row.Length;)
            {
                int end = begin + 1;
                while (end < row.Length && row[end].Column == row[end - 1].Column + 1) end++;
                Dictionary<string, WorkbookCandidateHeading> fields = new(StringComparer.Ordinal);
                bool ambiguous = false;
                for (int index = begin; index < end; index++)
                {
                    var cell = row[index];
                    if (!LiteralText(cell)) continue;
                    if (label(cell.Text.Trim()) is { Field: { } field, Unit: var unit } &&
                        !fields.TryAdd(field, new(cell, field, unit))) ambiguous = true;
                }
                if (!ambiguous && required.All(fields.ContainsKey))
                    yield return new(row[0].Row, row[begin].Column, row[end - 1].Column, fields);
                begin = end;
            }
        }
    }

    /// <summary>Sort a visible sheet into physical rows, rejecting duplicate native addresses instead of choosing a cell.</summary>
    internal static WorkbookCandidateCell[][]? Rows(IEnumerable<WorkbookCandidateCell> cells)
    {
        var rows = cells.GroupBy(cell => cell.Row).OrderBy(group => group.Key)
            .Select(group => group.OrderBy(cell => cell.Column).ToArray()).ToArray();
        return rows.Any(row => row.Select(cell => cell.Column).Distinct().Count() != row.Length) ? null : rows;
    }

    /// <summary>Read a single data value using the exact field column in this header, never the next nonempty cell.</summary>
    internal static WorkbookCandidateCell? Cell(WorkbookCandidateCell[] row, ValueTrackerTableHeader header, string field) =>
        header.Fields.TryGetValue(field, out var heading) ? row.FirstOrDefault(cell => cell.Column == heading.Cell.Column) : null;

    /// <summary>Check whether the worksheet cell is a stored text literal, suitable for headings or scope.</summary>
    internal static bool LiteralText(WorkbookCandidateCell? cell) => cell is
        { Kind: WorkbookFormat.Text, Evidence.CellSource: WorkbookFormat.Literal };

    /// <summary>Read a bounded, non-placeholder identifier from a direct native scalar rather than a formula result.</summary>
    internal static string? Identity(WorkbookCandidateCell? cell) =>
        cell is { Evidence.CellSource: WorkbookFormat.Literal, Kind: WorkbookFormat.Text or WorkbookFormat.Number } &&
        CandidateValues.IsIdentity(cell.Text) ? cell.Text.Trim() : null;

    /// <summary>Read a nonnegative native decimal without turning missing values or underflow into zero.</summary>
    internal static decimal? Number(WorkbookCandidateCell? cell) =>
        cell is { Kind: WorkbookFormat.Number, Evidence.CellSource: WorkbookFormat.Literal } &&
        decimal.TryParse(cell.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number) && number >= 0 &&
        NumberKey(cell.Text) is { } sourceKey && sourceKey == NumberKey(number.ToString(CultureInfo.InvariantCulture))
            ? number : null;

    /// <summary>Canonicalize digits and scale of a native decimal so an inexact decimal conversion is rejected.</summary>
    private static (string Digits, int Exponent)? NumberKey(string text)
    {
        var value = text.AsSpan().TrimStart('+');
        if (value.StartsWith('-')) value = value[1..];
        var marker = value.IndexOfAny('e', 'E');
        int exponent = 0;
        if (marker >= 0 && (!int.TryParse(value[(marker + 1)..], NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out exponent) || exponent is < -1000 or > 1000)) return null;
        var coefficient = (marker < 0 ? value : value[..marker]).ToString();
        var point = coefficient.IndexOf('.');
        if (point >= 0)
        {
            exponent -= coefficient.Length - point - 1;
            coefficient = coefficient.Remove(point, 1);
        }
        var digits = coefficient.TrimStart('0');
        var significant = digits.TrimEnd('0');
        return significant.Length == 0 ? (string.Empty, 0) : (significant, exponent + digits.Length - significant.Length);
    }

    /// <summary>Require exactly one source note declaring the finished-unit currency in the allowed area.</summary>
    internal static WorkbookCandidateCell? CostBasis(IEnumerable<WorkbookCandidateCell> notes, string currency) =>
        Basis(notes) is { } match && string.Equals(match.Currency, currency, StringComparison.OrdinalIgnoreCase) ? match.Cell : null;

    /// <summary>Identify the one literal cost-basis note even when inputs are unpriced or zero.</summary>
    internal static WorkbookCandidateCell? CostBasisNote(IEnumerable<WorkbookCandidateCell> notes) => Basis(notes)?.Cell;

    /// <summary>Read exactly one explicit finished-unit currency statement from notes in the same native block.</summary>
    private static (WorkbookCandidateCell Cell, string Currency)? Basis(IEnumerable<WorkbookCandidateCell> notes)
    {
        var matched = notes.Where(LiteralText).SelectMany(cell => cell.Text.Split('.', StringSplitOptions.TrimEntries)
            .Select(clause => (Cell: cell, Match: BasisNote.Match(clause))))
            .Where(note => note.Match.Success).Take(2).ToArray();
        return matched is [{ Cell: { } cell, Match: { } match }] ? (cell, match.Groups[1].Value) : null;
    }

    /// <summary>Build exact single-cell addresses in citation order within a known selected sheet.</summary>
    internal static ValueTrackerCitation Cite(Guid id, string sheet, IEnumerable<WorkbookCandidateCell?> cells) =>
        new(id, sheet, cells.Select(cell => cell?.Evidence.Locator.Range).OfType<string>().Distinct(StringComparer.Ordinal).ToArray());
}
