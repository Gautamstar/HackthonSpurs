namespace HackthonSpurs.Application.Queries;

/// <summary>Distinguish an absent, supported legacy/scoped, ambiguous or unsupported exact baseline.</summary>
public sealed record ProofCaseBaseline(string Kind, Guid? LineId);
