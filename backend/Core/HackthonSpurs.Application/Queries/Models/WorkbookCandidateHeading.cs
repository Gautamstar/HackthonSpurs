namespace HackthonSpurs.Application.Queries;

/// <summary>A located heading identifying the field and optional literal unit for its column.</summary>
internal sealed record WorkbookCandidateHeading(WorkbookCandidateCell Cell, string Field, string? Unit);
