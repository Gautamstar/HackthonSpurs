namespace HackthonSpurs.Application.Queries;

/// <summary>The original assertion and a bounded slice of its append-only history, in ascending version order.</summary>
public sealed record ReviewDetail(Guid DocumentId, string AssertionId, int ProjectionVersion, CandidateAssertion Source,
    int Version, ReviewDecision? LatestDecision, IReadOnlyList<ReviewDecision> History, int? NextAfterVersion);
