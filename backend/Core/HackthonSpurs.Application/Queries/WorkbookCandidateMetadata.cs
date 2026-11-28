using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Build additional native documentary claims independently of the original projection's bounded prefix.</summary>
internal static class WorkbookCandidateMetadata
{
    /// <summary>Append only complete metadata from sheets with explicit headings, adding synchronized row proof; ct cancels extraction.</summary>
    internal static bool Append(Dictionary<string, List<WorkbookCandidateCell>> sheets, CandidateProjectionBuffer legacy,
        List<CandidateWorkbookRowContext> contexts, CancellationToken ct)
    {
        CandidateProjectionBuffer extension = new();
        List<CandidateWorkbookRowContext> rows = [];
        try
        {
            foreach (var (name, cells) in sheets)
                if (cells.Any(cell => cell.Kind == WorkbookFormat.Text && cell.Text.Length <= Policy.MaxCandidateHeading &&
                    CandidateMetadata.Field(cell.Text.Trim()) is not null))
                    WorkbookCandidateRules.ReadRows(name, cells, extension, rows, metadata: true, ct);
        }
        catch (CandidateProjectionLimitException) { return false; }
        if (!legacy.TryAppend(extension)) return false;
        contexts.AddRange(rows);
        return true;
    }
}
