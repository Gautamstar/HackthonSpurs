namespace HackthonSpurs.Application.Queries;

/// <summary>One contiguous header area on a sheet, not a join with any neighbouring table.</summary>
internal sealed record WorkbookCandidateBlock(int FirstColumn, WorkbookCandidateHeading[] Headings);
