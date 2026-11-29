using System.Text.RegularExpressions;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Read a cited finished-unit standard cost without substituting material-only or selling prices.</summary>
internal static class ValueTrackerCosting
{
    private static readonly Regex StandardTitle = new(ValueTrackerWorkbookText.StandardCostingTitle,
        CandidateLabels.Matching | RegexOptions.NonBacktracking);
    private static readonly Regex Material = new(ValueTrackerWorkbookText.MaterialCostHeading,
        CandidateLabels.Matching | RegexOptions.NonBacktracking);
    private static readonly Regex Conversion = new(ValueTrackerWorkbookText.ConversionCostHeading,
        CandidateLabels.Matching | RegexOptions.NonBacktracking);
    private static readonly Regex UnitCost = new(ValueTrackerWorkbookText.FinishedUnitCostHeading,
        CandidateLabels.Matching | RegexOptions.NonBacktracking);

    /// <summary>Find one unambiguous exact product row in a selected costing publication, citing its revision when present.</summary>
    internal static (ValueTrackerAmount? Cost, string? Revision) Find(Guid id,
        IReadOnlyDictionary<string, List<WorkbookCandidateCell>> sheets, string productKey, CancellationToken ct)
    {
        var candidates = new List<(ValueTrackerAmount? Cost, string? Revision)>();
        foreach (var (sheet, cells) in sheets)
        {
            ct.ThrowIfCancellationRequested();
            var rows = ValueTrackerWorkbookTable.Rows(cells);
            if (rows is null) continue;
            foreach (var header in ValueTrackerWorkbookTable.Headers(rows, Heading, CandidateFields.PartId,
                ValueTrackerWorkbookText.MaterialField, ValueTrackerWorkbookText.ConversionField, CandidateFields.UnitCost))
            {
                var leading = rows.TakeWhile(row => row[0].Row < header.Row).SelectMany(row => row)
                    .Where(cell => cell.Column == header.FirstColumn && ValueTrackerWorkbookTable.LiteralText(cell)).ToArray();
                var titles = leading.Where(cell => StandardTitle.IsMatch(cell.Text.Trim())).Take(2).ToArray();
                if (titles is not [var title]) continue;
                var lastRow = header.Row;
                foreach (var row in rows.SkipWhile(row => row[0].Row <= header.Row))
                {
                    ct.ThrowIfCancellationRequested();
                    if (row[0].Row != ++lastRow || ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.PartId) is not { } product ||
                        ValueTrackerWorkbookTable.Identity(product) is not { } part) break;
                    if (!string.Equals(part, productKey, StringComparison.Ordinal)) continue;
                    candidates.Add(Read(id, sheet, header, row, leading, title, product));
                    if (candidates.Count > 1) return default;
                }
            }
        }
        return candidates.Count == 1 ? candidates[0] : default;
    }

    /// <summary>Read only an explicitly based standard finished cost and exact source scope for the matching product row.</summary>
    private static (ValueTrackerAmount? Cost, string? Revision) Read(Guid id, string sheet, ValueTrackerTableHeader header,
        WorkbookCandidateCell[] row, WorkbookCandidateCell[] leading, WorkbookCandidateCell title, WorkbookCandidateCell product)
    {
        var cell = ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.UnitCost);
        var revision = ValueTrackerWorkbookTable.Cell(row, header, ValueTrackerWorkbookText.RevisionField);
        var unit = header.Fields[CandidateFields.UnitCost];
        if (unit.Unit is not { } currency || header.Fields[ValueTrackerWorkbookText.MaterialField].Unit != currency ||
            header.Fields[ValueTrackerWorkbookText.ConversionField].Unit != currency ||
            ValueTrackerWorkbookTable.CostBasis(leading.Where(note => note.Row > title.Row), currency) is not { } basis ||
            ValueTrackerWorkbookTable.Number(cell) is not { } amount) return default;
        var source = ValueTrackerWorkbookTable.Cite(id, sheet,
            [cell, unit.Cell, basis, product, header.Fields[CandidateFields.PartId].Cell, title,
             revision, header.Fields.GetValueOrDefault(ValueTrackerWorkbookText.RevisionField)?.Cell]);
        return (new(amount, currency, ValueTrackerWire.StandardCostPerFinishedUnit, source),
            ValueTrackerWorkbookTable.Identity(revision));
    }

    /// <summary>Accept finished cost columns only with a controlled explicit cost label and its own currency.</summary>
    private static (string? Field, string? Currency) Heading(string text)
    {
        if (text.Equals(ValueTrackerWorkbookText.CostingPartHeading, StringComparison.OrdinalIgnoreCase))
            return (CandidateFields.PartId, null);
        if (text.Equals(ValueTrackerWorkbookText.CostingRevisionHeading, StringComparison.OrdinalIgnoreCase))
            return (ValueTrackerWorkbookText.RevisionField, null);

        foreach (var (field, pattern) in new[] { (ValueTrackerWorkbookText.MaterialField, Material),
            (ValueTrackerWorkbookText.ConversionField, Conversion), (CandidateFields.UnitCost, UnitCost) })
        {
            var match = pattern.Match(text);
            if (match.Success) return (field, CandidateValues.CanonicalUnit(CandidateFields.UnitCost, match.Groups[1].Value));
        }
        return default;
    }
}
