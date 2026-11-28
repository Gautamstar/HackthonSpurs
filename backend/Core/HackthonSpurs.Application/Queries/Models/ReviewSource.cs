namespace HackthonSpurs.Application.Queries;

/// <summary>Keep the original assertion and the projection version that minted its identity.</summary>
public sealed record ReviewSource(ReviewTarget Target, int ProjectionVersion, CandidateAssertion Assertion);
