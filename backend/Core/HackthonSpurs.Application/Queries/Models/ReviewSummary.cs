namespace HackthonSpurs.Application.Queries;

/// <summary>Expose an assertion and its current version without loading its entire history.</summary>
public sealed record ReviewSummary(string AssertionId, CandidateAssertion Source, int Version, ReviewDecision? LatestDecision);
