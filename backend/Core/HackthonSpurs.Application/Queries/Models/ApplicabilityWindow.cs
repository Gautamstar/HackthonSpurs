namespace HackthonSpurs.Application.Queries;

/// <summary>Two independent bounded probes, already separated by exact recorded counterpart identity.</summary>
public sealed record ApplicabilityWindow(IReadOnlyList<ApplicabilityLink> Links, IReadOnlyList<ApplicabilityRow> Candidates);
