using System.Text.Json;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Apply an explicit native BOM header to actual cells in each independent component row.</summary>
internal static class WorkbookCandidateRules
{
    /// <summary>Extract only from declared visible sheets and real, bounded single-cell native fragments.</summary>
    internal static CandidateProjection Project(Guid id, JsonElement root, JsonElement fragments, CancellationToken ct)
    {
        var sheets = WorkbookPublishedCells.Read(root, fragments, ct);
        CandidateProjectionBuffer buffer = new();
        List<CandidateWorkbookRowContext> contexts = [];
        foreach (var (name, sheet) in sheets)
            ReadRows(name, sheet.Where(cell => cell.Kind != WorkbookFormat.Date), buffer, contexts, metadata: false, ct);
        bool omitted = !WorkbookCandidateMetadata.Append(sheets, buffer, contexts, ct) ||
            !WorkbookBomProductCandidates.Append(id, sheets, buffer, contexts, ct) ||
            !WorkbookCandidateMetadata.AppendValidityStarts(sheets, buffer, contexts, ct);
        return new(id, CandidateLexicon.Version, buffer.Assertions) { WorkbookRows = contexts, ExtensionOmitted = omitted };
    }

    /// <summary>Read rows in original order, recording the exact header block while keeping version-one fields as an intact prefix.</summary>
    internal static void ReadRows(string name, IEnumerable<WorkbookCandidateCell> sheet, CandidateProjectionBuffer destination,
        List<CandidateWorkbookRowContext> contexts, bool metadata, CancellationToken ct,
        HashSet<CandidateWorkbookRowContext>? existingRows = null)
    {
        bool validityStartsOnly = existingRows is not null;
        List<WorkbookCandidateBlock> blocks = [];
        int previousRow = 0;
        foreach (var group in sheet.GroupBy(cell => cell.Row).OrderBy(group => group.Key))
        {
            ct.ThrowIfCancellationRequested();
            if (group.Key != previousRow + 1) blocks.Clear();
            previousRow = group.Key;
            var cells = group.OrderBy(cell => cell.Column).ToArray();
            var row = cells.ToDictionary(cell => cell.Column);
            var newBlocks = ReadBlocks(cells, metadata, validityStartsOnly);
            if (newBlocks.Count > 0)
            {
                blocks = newBlocks;
                continue;
            }
            blocks.RemoveAll(block => IsSummaryRow(row, cells, block));
            foreach (var block in blocks)
            {
                if (!HasPart(row, block.Headings) || metadata && !block.Headings.Any(heading => CandidateMetadata.IsMetadata(heading.Field)))
                    continue;
                var context = new CandidateWorkbookRowContext(name, block.Headings[0].Cell.Row, block.FirstColumn, group.Key);
                if (existingRows is not null && !existingRows.Contains(context)) continue;
                var assertions = ProjectRow(row, block.Headings, validityStartsOnly);
                if (metadata && !validityStartsOnly && HasLegacyShape(block.Headings))
                    assertions.RemoveAll(assertion => !CandidateMetadata.IsMetadata(assertion.Field));
                destination.Add(assertions);
                for (int index = 0; index < assertions.Count; index++) contexts.Add(context);
            }
        }
    }

    /// <summary>Split a header row on missing physical columns; no auxiliary label can cross a blank separation.</summary>
    private static List<WorkbookCandidateBlock> ReadBlocks(WorkbookCandidateCell[] row, bool metadata, bool validityStarts)
    {
        List<WorkbookCandidateBlock> blocks = [];
        for (int begin = 0; begin < row.Length;)
        {
            int end = begin + 1;
            while (end < row.Length && row[end].Column == row[end - 1].Column + 1) end++;
            var headings = ReadHeadings(row.AsSpan(begin, end - begin), metadata, validityStarts);
            if (headings.Length > 0) blocks.Add(new(row[begin].Column, headings));
            begin = end;
        }
        return blocks;
    }

    /// <summary>Accept a header only when it declares a part column and another meaningful field.</summary>
    private static WorkbookCandidateHeading[] ReadHeadings(ReadOnlySpan<WorkbookCandidateCell> row, bool metadata, bool validityStarts)
    {
        List<WorkbookCandidateHeading> headings = [];
        foreach (var cell in row)
        {
            if (cell.Kind != WorkbookFormat.Text) continue;
            var (field, unit) = CandidateLabels.Heading(cell.Text);
            if (field is not null) headings.Add(new(cell, field, unit));
            else if (validityStarts && WorkbookCandidateMetadata.IsValidityStart(cell))
                headings.Add(new(cell, CandidateFields.ValidFrom, null));
            else if (metadata && cell.Text.Length <= Policy.MaxCandidateHeading && CandidateMetadata.Field(cell.Text.Trim()) is { } extra)
                headings.Add(new(cell, extra, null));
        }
        if (!headings.Any(heading => heading.Field == CandidateFields.PartId) ||
            !headings.Any(heading => heading.Field != CandidateFields.PartId && !CandidateLabels.IsAuxiliary(heading.Field)))
            return [];
        if (headings.Count > Policy.MaxCandidateHeadingColumns ||
            headings.GroupBy(heading => heading.Field).Any(group => IsUnitHeading(group.Key) &&
                group.Count() > Policy.MaxCandidateUnitColumns))
            throw new CandidateProjectionLimitException();
        return headings.ToArray();
    }

    /// <summary>Detect the original BOM heading shape without treating metadata as the required second field.</summary>
    private static bool HasLegacyShape(WorkbookCandidateHeading[] headings) => headings.Any(heading =>
        heading.Field != CandidateFields.PartId && !CandidateLabels.IsAuxiliary(heading.Field) && !CandidateMetadata.IsMetadata(heading.Field));

    /// <summary>Identify auxiliary headings that can supply located currency or unit evidence.</summary>
    private static bool IsUnitHeading(string field) => field is CandidateFields.Currency or CandidateFields.QuantityUnit or CandidateFields.MassUnit;

    /// <summary>Recognize a total within this block's leading, identifying or description cells, never from the cost itself.</summary>
    private static bool IsSummaryRow(IReadOnlyDictionary<int, WorkbookCandidateCell> row, WorkbookCandidateCell[] cells,
        WorkbookCandidateBlock block)
    {
        var lastIdentity = block.Headings.Where(heading => heading.Field is CandidateFields.PartId or CandidateFields.LineId)
            .Max(heading => heading.Cell.Column);
        return cells.Any(cell => cell.Column >= block.FirstColumn && cell.Column <= lastIdentity && CandidateValues.IsSummary(cell.Text)) ||
            block.Headings.Any(heading => heading.Field == CandidateLexicon.Description &&
                row.TryGetValue(heading.Cell.Column, out var cell) && CandidateValues.IsSummary(cell.Text));
    }

    /// <summary>Require a located non-placeholder part value to interpret a row as a BOM component.</summary>
    private static bool HasPart(IReadOnlyDictionary<int, WorkbookCandidateCell> row, WorkbookCandidateHeading[] headings) =>
        headings.Any(heading => heading.Field == CandidateFields.PartId &&
            row.TryGetValue(heading.Cell.Column, out var cell) && cell.Kind != WorkbookFormat.Date && CandidateValues.IsIdentity(cell.Text));

    /// <summary>Project each encountered assertion and retain the provenance of its heading and explicitly reported units.</summary>
    private static List<CandidateAssertion> ProjectRow(IReadOnlyDictionary<int, WorkbookCandidateCell> row,
        WorkbookCandidateHeading[] headings, bool validityStartsOnly)
    {
        List<CandidateAssertion> assertions = [];
        foreach (var heading in headings)
        {
            if (validityStartsOnly && heading.Field != CandidateFields.ValidFrom ||
                CandidateLabels.IsAuxiliary(heading.Field) || !row.TryGetValue(heading.Cell.Column, out var value) ||
                value.Kind == WorkbookFormat.Date && heading.Field is not (
                    CandidateFields.DocumentDate or CandidateFields.ValidTo or CandidateFields.ValidFrom)) continue;
            List<CandidateEvidence> evidence = [value.Evidence, heading.Cell.Evidence];
            List<string> units = [];
            if (heading.Unit is not null) units.Add(heading.Unit);
            if (CandidateValues.UnitField(heading.Field) is { } unitField)
                foreach (var unitHeading in UnitHeadings(heading, unitField, headings))
                    if (row.TryGetValue(unitHeading.Cell.Column, out var unit) && unit.Kind != WorkbookFormat.Date)
                    {
                        evidence.Add(unit.Evidence);
                        evidence.Add(unitHeading.Cell.Evidence);
                        units.Add(unit.Text);
                    }
            assertions.Add(CandidateValues.Create(heading.Field, value.Text, evidence, units, value.Kind == WorkbookFormat.Number));
        }
        CandidateConflicts.Mark(assertions);
        return assertions;
    }

    /// <summary>Use a dedicated unit heading or, for net mass without a quantity field, a directly adjacent generic unit heading.</summary>
    private static IEnumerable<WorkbookCandidateHeading> UnitHeadings(WorkbookCandidateHeading field, string unitField,
        WorkbookCandidateHeading[] headings)
    {
        var dedicated = headings.Where(heading => heading.Field == unitField).ToArray();
        return dedicated.Length == 0 && unitField == CandidateFields.MassUnit &&
            headings.All(heading => heading.Field != CandidateFields.Quantity)
            ? headings.Where(heading => heading.Field == CandidateFields.QuantityUnit && heading.Cell.Column == field.Cell.Column + 1)
            : dedicated;
    }
}
