namespace HackthonSpurs.Documents.Persistence;

/// <summary>Immutable source assertion captured atomically with its first review decision.</summary>
internal sealed class CandidateReviewSnapshot
{
    public Guid DocumentId { get; init; }
    public required string AssertionId { get; init; }
    public int ProjectionVersion { get; init; }
    public required string SourceJson { get; init; }
    public List<CandidateReviewEvent> Decisions { get; } = [];
}
