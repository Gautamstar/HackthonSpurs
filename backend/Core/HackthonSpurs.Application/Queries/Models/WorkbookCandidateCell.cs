namespace HackthonSpurs.Application.Queries;

/// <summary>A location and stored scalar from a visible native worksheet; never a printed cell estimate.</summary>
internal sealed record WorkbookCandidateCell(int Row, int Column, string Text, string Kind, CandidateEvidence Evidence);
