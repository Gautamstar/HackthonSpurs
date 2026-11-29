namespace HackthonSpurs.Application.Queries;

/// <summary>A defensible engineering table with one explicit title, released revision, and physical header block.</summary>
internal sealed record ValueTrackerBomSheet(ValueTrackerScope Scope, WorkbookCandidateCell Title,
    ValueTrackerTableHeader Header, IReadOnlyList<WorkbookCandidateCell[]> Rows,
    IReadOnlyList<WorkbookCandidateCell> BasisNotes, bool InputsComplete);
