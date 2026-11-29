namespace HackthonSpurs.Application.Queries;

/// <summary>Report the exact current review head and immutable cited assertion; zero means not yet reviewed.</summary>
public sealed record ProofCaseClaim(string AssertionId, int Version, string Field, string? ReviewAction, CandidateAssertion Assertion,
    string LocationKind, string? ReviewedValue, string? ReviewedUnit);
