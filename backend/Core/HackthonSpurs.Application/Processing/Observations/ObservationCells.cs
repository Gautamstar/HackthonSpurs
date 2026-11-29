using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Processing;

/// <summary>Interpret explicit column labels and source values without changing the historical review projector.</summary>
internal static class ObservationCells
{
    private static readonly Dictionary<string, string> Aliases = ObservationHeaders.Aliases.Split('|')
        .Select(entry => entry.Split('=')).ToDictionary(pair => pair[0], pair => pair[1], StringComparer.OrdinalIgnoreCase);

    /// <summary>Resolve a literal header cell into a field and optional unit printed in that header.</summary>
    internal static WorkbookCandidateHeading? Heading(WorkbookCandidateCell cell)
    {
        if (cell.Kind != WorkbookFormat.Text || cell.Evidence.CellSource != WorkbookFormat.Literal) return null;
        var label = cell.Text.Trim();
        var (field, unit) = CandidateLabels.Heading(label);
        field = Aliases.GetValueOrDefault(label) ?? field ?? CandidateMetadata.Field(label);
        if (field is null && CandidateMetadata.IsValidityStartLabel(label)) field = CandidateFields.ValidFrom;
        return field is null ? null : new(cell, field, unit);
    }

    /// <summary>Preserve one observed coordinate, including cached or unavailable formula provenance.</summary>
    internal static ObservationEvidence Evidence(WorkbookCandidateCell cell) =>
        new(new(Wire.Cells, Sheet: cell.Evidence.Locator.Sheet, Range: cell.Evidence.Locator.Range,
            Row: cell.Row, Column: cell.Column), cell.Text, cell.Evidence.CellSource ?? cell.Kind);

    /// <summary>Retain an untyped source cell, without inferring semantics from its position alone.</summary>
    internal static ObservationField Raw(WorkbookCandidateCell cell) =>
        new(ObservationWire.SourceText, cell.Text, null, null, ObservationWire.Observed, [Evidence(cell)]);

    /// <summary>Interpret a headed cell using only its value, heading, and the unit printed on the same row.</summary>
    internal static ObservationField Interpret(WorkbookCandidateHeading heading, WorkbookCandidateCell? cell,
        WorkbookCandidateHeading? unitHeading, WorkbookCandidateCell? unitCell)
    {
        var field = heading.Field;
        var name = field == CandidateFields.QuantityUnit ? ObservationWire.Unit : field;
        if (cell is null) return new(name, null, null, null, ObservationWire.Missing, [Evidence(heading.Cell)]);
        List<ObservationEvidence> source = [Evidence(cell), Evidence(heading.Cell)];
        List<string> units = [];
        if (heading.Unit is not null) units.Add(heading.Unit);
        if (unitHeading is not null && unitCell is not null)
        {
            source.Add(Evidence(unitCell));
            source.Add(Evidence(unitHeading.Cell));
            units.Add(unitCell.Text);
        }
        var parsed = CandidateValues.Create(field, cell.Text, [], units, cell.Kind == WorkbookFormat.Number);
        var value = field == CandidateLexicon.Description && cell.Text.Length <= Policy.MaxCandidateValue
            ? cell.Text : parsed.NormalizedValue;
        if (cell.Kind is not (WorkbookFormat.Text or WorkbookFormat.Number or WorkbookFormat.Date)) value = null;
        return new(name, cell.Text, value, parsed.Unit,
            value is null ? CandidateLexicon.Unresolved : CandidateLexicon.Candidate, source);
    }
}
