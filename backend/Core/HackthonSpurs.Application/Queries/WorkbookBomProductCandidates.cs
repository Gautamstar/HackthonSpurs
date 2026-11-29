using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Append a reviewable product token printed in a released BOM title, without changing prior assertion identities.</summary>
internal static class WorkbookBomProductCandidates
{
    /// <summary>Attach the real title citation to each already-projected physical input row only when no product column exists.</summary>
    internal static bool Append(Guid id, Dictionary<string, List<WorkbookCandidateCell>> sheets, CandidateProjectionBuffer original,
        List<CandidateWorkbookRowContext> contexts, CancellationToken ct)
    {
        CandidateProjectionBuffer extension = new();
        List<CandidateWorkbookRowContext> added = [];
        var existing = contexts.ToHashSet();
        try
        {
            foreach (var (name, cells) in sheets)
            {
                if (ValueTrackerBomTables.Find(id, name, cells, ct) is not { } bom ||
                    bom.Header.Fields.ContainsKey(CandidateFields.ProductId)) continue;
                foreach (var row in bom.Rows)
                {
                    ct.ThrowIfCancellationRequested();
                    var context = new CandidateWorkbookRowContext(name, bom.Header.Row, bom.Header.FirstColumn, row[0].Row);
                    if (!existing.Contains(context)) continue;
                    var line = ValueTrackerWorkbookTable.Cell(row, bom.Header, CandidateFields.LineId);
                    var part = ValueTrackerWorkbookTable.Cell(row, bom.Header, CandidateFields.PartId);
                    if (ValueTrackerWorkbookTable.Identity(line) is null || ValueTrackerWorkbookTable.Identity(part) is null)
                        continue;
                    extension.Add([CandidateValues.Create(CandidateFields.ProductId, bom.Scope.ProductKey,
                        [bom.Title.Evidence, line!.Evidence, part!.Evidence])]);
                    added.Add(context);
                }
            }
        }
        catch (CandidateProjectionLimitException) { return false; }
        if (!original.TryAppend(extension)) return false;
        contexts.AddRange(added);
        return true;
    }
}
