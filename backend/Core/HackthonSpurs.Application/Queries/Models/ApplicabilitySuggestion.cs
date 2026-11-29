namespace HackthonSpurs.Application.Queries;

/// <summary>An unconfirmed possibility with concrete checks and differences, never a link or consumed proof.</summary>
public sealed record ApplicabilitySuggestion(ApplicabilityReference Target, string State,
    IReadOnlyList<ApplicabilityCheck> Checks, IReadOnlyList<string> Reasons);
