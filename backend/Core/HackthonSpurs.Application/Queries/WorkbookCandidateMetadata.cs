using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Build additional native documentary claims independently of the original projection's bounded prefix.</summary>
internal static class WorkbookCandidateMetadata
{
    /// <summary>Recognize a bounded explicit native start heading without changing the old metadata lane.</summary>
    internal static bool IsValidityStart(WorkbookCandidateCell cell) =>
        cell.Kind == WorkbookFormat.Text && cell.Text.Length <= Policy.MaxCandidateHeading &&
        CandidateMetadata.IsValidityStartLabel(cell.Text.Trim());

    /// <summary>Append native validity starts last, leaving all earlier metadata and titled BOM-product IDs unchanged.</summary>
    internal static bool AppendValidityStarts(Dictionary<string, List<WorkbookCandidateCell>> sheets,
        CandidateProjectionBuffer prior, List<CandidateWorkbookRowContext> contexts, CancellationToken ct)
    {
        CandidateProjectionBuffer extension = new();
        List<CandidateWorkbookRowContext> rows = [];
        var existing = contexts.ToHashSet();
        try
        {
            foreach (var (name, cells) in sheets)
                if (cells.Any(IsValidityStart))
                    WorkbookCandidateRules.ReadRows(name, cells, extension, rows, metadata: true, ct, existing);
        }
        catch (CandidateProjectionLimitException) { return false; }
        if (!prior.TryAppend(extension)) return false;
        contexts.AddRange(rows);
        return true;
    }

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
