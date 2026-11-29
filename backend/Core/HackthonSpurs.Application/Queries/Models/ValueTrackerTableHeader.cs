namespace HackthonSpurs.Application.Queries;

/// <summary>A single contiguous header block and its unique recognized field columns.</summary>
internal sealed record ValueTrackerTableHeader(int Row, int FirstColumn, int LastColumn,
    IReadOnlyDictionary<string, WorkbookCandidateHeading> Fields);
