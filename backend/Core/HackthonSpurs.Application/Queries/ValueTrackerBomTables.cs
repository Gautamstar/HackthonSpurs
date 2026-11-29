using System.Text.RegularExpressions;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Recognize a released engineering BOM and project only its exact physical input block.</summary>
internal static class ValueTrackerBomTables
{
    private static readonly Regex Title = new(ValueTrackerWorkbookText.BomTitle, CandidateLabels.Matching | RegexOptions.NonBacktracking);
    private static readonly Regex Drawing = new(ValueTrackerWorkbookText.BomDrawing, CandidateLabels.Matching | RegexOptions.NonBacktracking);
    private static readonly Regex Status = new(ValueTrackerWorkbookText.BomStatus, CandidateLabels.Matching | RegexOptions.NonBacktracking);
    private static readonly Regex Footer = new(ValueTrackerWorkbookText.BomFooter, CandidateLabels.Matching | RegexOptions.NonBacktracking);
    private static readonly Regex SuggestedHsHeading = new(ValueTrackerWorkbookText.SuggestedHsHeading,
        CandidateLabels.Matching | RegexOptions.NonBacktracking);

    /// <summary>Locate one explicitly scoped engineering table in a visible sheet, abstaining on ambiguous headings or revision status.</summary>
    internal static ValueTrackerBomSheet? Find(Guid id, string name, IReadOnlyList<WorkbookCandidateCell> cells, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var rows = ValueTrackerWorkbookTable.Rows(cells);
        if (rows is null || !CandidateValues.IsIdentity(name)) return null;
        var headers = ValueTrackerWorkbookTable.Headers(rows, CandidateLabels.Heading, CandidateFields.LineId, CandidateFields.PartId)
            .Take(2).ToArray();
        if (headers is not [var header]) return null;

        var metadata = rows.TakeWhile(row => row[0].Row < header.Row).SelectMany(row => row)
            .Where(cell => cell.Column == header.FirstColumn && ValueTrackerWorkbookTable.LiteralText(cell)).ToArray();
        var titles = metadata.Select(cell => (Cell: cell, Match: Title.Match(cell.Text.Trim())))
            .Where(item => item.Match.Success).Take(2).ToArray();
        if (titles is not [{ Cell: { } title, Match: { } titleMatch }] ||
            !string.Equals(titleMatch.Groups[1].Value, name, StringComparison.Ordinal)) return null;
        var declarations = metadata.Where(cell => cell.Row > title.Row).SelectMany(cell =>
            cell.Text.Split('|', StringSplitOptions.TrimEntries).Select(clause => (Cell: cell, Clause: clause))).ToArray();
        var drawings = declarations.Where(item => item.Clause.StartsWith(ValueTrackerWorkbookText.BomDrawingPrefix, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToArray();
        var statuses = declarations.Where(item => item.Clause.StartsWith(ValueTrackerWorkbookText.BomStatusPrefix, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToArray();
        if (drawings is not [var setDrawing] || statuses is not [var setStatus] ||
            Drawing.Match(setDrawing.Clause) is not { Success: true } drawing ||
            Status.Match(setStatus.Clause) is not { Success: true } status) return null;
        var revisionKey = drawing.Groups[2].Value;
        var statusRevision = status.Groups[2];
        if (statusRevision.Success && !string.Equals(statusRevision.Value, revisionKey, StringComparison.Ordinal)) return null;

        List<WorkbookCandidateCell[]> inputs = [];
        List<WorkbookCandidateCell> basisNotes = [];
        var seenLines = new HashSet<string>(StringComparer.Ordinal);
        bool ended = false, complete = true;
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            if (row[0].Row == header.Row) continue;
            if (row[0].Row < header.Row)
            {
                basisNotes.AddRange(row.Where(cell => cell.Column == header.FirstColumn));
                continue;
            }
            if (IsBlockFooter(row, header))
            {
                ended = true;
                basisNotes.AddRange(row.Where(cell => cell.Column == header.FirstColumn));
                continue;
            }
            if (!IsInput(row, header))
            {
                basisNotes.AddRange(row.Where(cell => cell.Column == header.FirstColumn));
                continue;
            }
            if (ended)
            {
                complete = false;
                continue;
            }
            if (ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.ProductId) is { } product &&
                !string.Equals(ValueTrackerWorkbookTable.Identity(product), name, StringComparison.Ordinal))
            {
                complete = false;
                continue;
            }
            if (!HasIdentity(row, header)) complete = false;
            var line = ValueTrackerWorkbookTable.Identity(ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.LineId));
            if (line is not null && !seenLines.Add(line)) complete = false;
            inputs.Add(row);
        }
        var source = ValueTrackerWorkbookTable.Cite(id, name, [title, setDrawing.Cell, setStatus.Cell]);
        var scope = new ValueTrackerScope(name, revisionKey, drawing.Groups[1].Value, status.Groups[1].Value, source);
        return new(scope, title, header, inputs, basisNotes, complete);
    }

    /// <summary>Project the exact input row under the selected BOM scope, leaving missing or incompatible values null.</summary>
    internal static ValueTrackerInput Input(ValueTrackerBomSheet bom, WorkbookCandidateCell[] row)
    {
        var scope = bom.Scope;
        var header = bom.Header;
        var line = ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.LineId);
        var part = ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.PartId);
        var description = ValueTrackerWorkbookTable.Cell(row, header, CandidateLexicon.Description);
        var quantity = ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.Quantity);
        var unit = ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.QuantityUnit);
        var lot = ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.LotId);
        var supplierId = ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.SupplierId);
        var supplier = ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.Supplier);
        var unitName = ValueTrackerWorkbookTable.LiteralText(unit) ? CandidateValues.CanonicalUnit(CandidateFields.Quantity, unit!.Text) : null;
        var source = ValueTrackerWorkbookTable.Cite(scope.Source.DocumentId, scope.ProductKey,
            [line, part, description, quantity, unit, lot, supplierId, supplier,
             ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.UnitCost),
             ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.ExtendedCost)]);
        return new(ValueTrackerWorkbookTable.Identity(line), ValueTrackerWorkbookTable.Identity(part),
            ValueTrackerWorkbookTable.LiteralText(description) ? description!.Text.Trim() : null,
            ValueTrackerWorkbookTable.Number(quantity), unitName,
            unitName is null ? null : Amount(bom, row, CandidateFields.UnitCost, ValueTrackerWire.PerInputUnit, [unit, header.Fields[CandidateFields.QuantityUnit].Cell]),
            Amount(bom, row, CandidateFields.ExtendedCost, ValueTrackerWire.MaterialPerFinishedUnit, []),
            source, row[0].Row, header.Row, header.FirstColumn,
            ValueTrackerWorkbookTable.Identity(lot), ValueTrackerWorkbookTable.Identity(supplierId),
            ValueTrackerWorkbookTable.LiteralText(supplier) ? CandidateValues.Create(CandidateFields.Supplier, supplier!.Text, []).NormalizedValue : null,
            HsHint(bom, row));
    }

    /// <summary>Report only a literal code under an explicitly suggested input HS heading, retaining its original precision and layout.</summary>
    private static ValueTrackerHsHint? HsHint(ValueTrackerBomSheet bom, WorkbookCandidateCell[] row)
    {
        var value = ValueTrackerWorkbookTable.Cell(row, bom.Header, CandidateFields.SuggestedHs);
        if (!bom.Header.Fields.TryGetValue(CandidateFields.SuggestedHs, out var heading) ||
            !SuggestedHsHeading.IsMatch(heading.Cell.Text.Trim()) ||
            value is not { Evidence.CellSource: WorkbookFormat.Literal, Kind: WorkbookFormat.Text or WorkbookFormat.Number } ||
            CandidateValues.Create(CandidateFields.SuggestedHs, value.Text, []).NormalizedValue is null) return null;

        return new(value.Text, ValueTrackerWorkbookTable.Cite(bom.Scope.Source.DocumentId, bom.Scope.ProductKey, [value, heading.Cell]));
    }

    /// <summary>Project a table cell only under its explicit currency and, for extensions, finished-unit basis.</summary>
    private static ValueTrackerAmount? Amount(ValueTrackerBomSheet bom, WorkbookCandidateCell[] row, string field,
        string basis, IReadOnlyList<WorkbookCandidateCell?> context)
    {
        var value = ValueTrackerWorkbookTable.Cell(row, bom.Header, field);
        if (!bom.Header.Fields.TryGetValue(field, out var heading) ||
            ExplicitCurrency(heading, row, bom.Header) is not { } currency ||
            ValueTrackerWorkbookTable.Number(value) is not { } amount) return null;

        var currencyCell = ValueTrackerWorkbookTable.Cell(row, bom.Header, CandidateFields.Currency);
        var currencyHeading = bom.Header.Fields.GetValueOrDefault(CandidateFields.Currency)?.Cell;
        var note = basis == ValueTrackerWire.MaterialPerFinishedUnit
            ? ValueTrackerWorkbookTable.CostBasis(bom.BasisNotes, currency) : null;
        if (basis == ValueTrackerWire.MaterialPerFinishedUnit && note is null) return null;
        return new(amount, currency, basis, ValueTrackerWorkbookTable.Cite(bom.Scope.Source.DocumentId, bom.Scope.ProductKey,
            new[] { value, heading.Cell, currencyCell, currencyHeading, note }.Concat(context)));
    }

    /// <summary>Require a declared currency in this same block without a conflicting currency column.</summary>
    private static string? ExplicitCurrency(WorkbookCandidateHeading heading, WorkbookCandidateCell[] row, ValueTrackerTableHeader header)
    {
        var declared = heading.Unit is null ? null : CandidateValues.CanonicalUnit(heading.Field, heading.Unit);
        var currency = ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.Currency);
        if (currency is null) return declared;
        var fromCell = ValueTrackerWorkbookTable.LiteralText(currency) ? CandidateValues.CanonicalUnit(heading.Field, currency.Text) : null;
        return declared is null || declared == fromCell ? fromCell : null;
    }

    /// <summary>Retain incomplete inputs with a footprint in a named component column, but not lone narrative lead text.</summary>
    private static bool IsInput(WorkbookCandidateCell[] row, ValueTrackerTableHeader header) =>
        HasIdentity(row, header) || header.Fields.Values.Any(heading =>
            heading.Cell.Column != header.FirstColumn && row.Any(cell => cell.Column == heading.Cell.Column)) ||
        row.Any(cell => cell.Column == header.FirstColumn && cell.Kind is
            WorkbookFormat.Number or WorkbookFormat.FormulaUnavailable or WorkbookFormat.FormulaCachedEmptyText or WorkbookFormat.Error);

    /// <summary>Identify physical rows anchored by a readable line or part rather than only incomplete cells.</summary>
    private static bool HasIdentity(WorkbookCandidateCell[] row, ValueTrackerTableHeader header) =>
        ValueTrackerWorkbookTable.Identity(ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.LineId)) is not null ||
        ValueTrackerWorkbookTable.Identity(ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.PartId)) is not null;

    /// <summary>Recognize a printed summary or note in the actual block's lead and description fields.</summary>
    private static bool IsBlockFooter(WorkbookCandidateCell[] row, ValueTrackerTableHeader header) =>
        new[] { row.FirstOrDefault(cell => cell.Column == header.FirstColumn),
            ValueTrackerWorkbookTable.Cell(row, header, CandidateFields.PartId),
            ValueTrackerWorkbookTable.Cell(row, header, CandidateLexicon.Description) }
            .OfType<WorkbookCandidateCell>().Any(cell => ValueTrackerWorkbookTable.LiteralText(cell) &&
                (CandidateValues.IsSummary(cell.Text) || Footer.IsMatch(cell.Text.Trim())));
}
