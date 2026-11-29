using System.Globalization;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Read the worksheet's actual published cost-basis date independently of cost completeness or the evidence clock.</summary>
internal static class TrackerPrintedBasis
{
    /// <summary>Accept one exact date in the same blank-separated native note area as the selected BOM basis, never from the optional costing receipt.</summary>
    internal static TrackerCostBasisDate? Date(ValueTrackerBomSheet bom, IReadOnlyList<WorkbookCandidateCell> source)
    {
        var basis = ValueTrackerWorkbookTable.CostBasisNote(bom.BasisNotes);
        if (basis is null) return null;
        var labelled = bom.BasisNotes.Where(cell => cell.Text.Trim().StartsWith(ObservationHeaders.BasisDatePrefix,
            StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if (labelled is not [var cell] || !ValueTrackerWorkbookTable.LiteralText(cell) ||
            (cell.Row < bom.Header.Row) != (basis.Row < bom.Header.Row) || !SameNoteArea(source, bom.Header, cell, basis) ||
            !DateOnly.TryParseExact(cell.Text.Trim()[ObservationHeaders.BasisDatePrefix.Length..].Trim(), ProductWire.IsoDate,
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return null;
        return new(date, ValueTrackerWorkbookTable.Cite(bom.Scope.Source.DocumentId, bom.Scope.ProductKey, [cell]));
    }

    /// <summary>Allow visual spacing only inside header's own block; intervening content may indicate a different basis.</summary>
    private static bool SameNoteArea(IReadOnlyList<WorkbookCandidateCell> source, ValueTrackerTableHeader header,
        WorkbookCandidateCell date, WorkbookCandidateCell basis)
    {
        int after = Math.Min(date.Row, basis.Row), before = Math.Max(date.Row, basis.Row);
        return date.Column == basis.Column && !source.Any(cell => cell.Row > after && cell.Row < before &&
            cell.Column >= header.FirstColumn && cell.Column <= header.LastColumn &&
            (!ValueTrackerWorkbookTable.LiteralText(cell) || !string.IsNullOrWhiteSpace(cell.Text)));
    }
}
