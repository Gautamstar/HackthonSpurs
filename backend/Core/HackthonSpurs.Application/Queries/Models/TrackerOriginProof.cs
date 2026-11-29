namespace HackthonSpurs.Application.Queries;

/// <summary>A current qualified linked origin assertion and its original evidence.</summary>
public sealed record TrackerOriginProof(Guid DocumentId, string AssertionId, int Version, string Field,
    string Country, CandidateAssertion Source);
