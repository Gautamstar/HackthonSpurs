namespace HackthonSpurs.Application.Queries;

/// <summary>Versioned field assertions scoped to one opaque receipt, not accepted product facts.</summary>
public sealed record CandidateProjection(Guid DocumentId, int Version, IReadOnlyList<CandidateAssertion> Assertions);
