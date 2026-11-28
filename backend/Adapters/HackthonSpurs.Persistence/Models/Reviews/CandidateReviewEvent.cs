using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Documents.Persistence;

/// <summary>Append-only review audit row scoped to one original assertion snapshot.</summary>
internal sealed class CandidateReviewEvent
{
    public Guid DocumentId { get; init; }
    public required string AssertionId { get; init; }
    public int Version { get; init; }
    public Guid OperationId { get; init; }
    public required string Fingerprint { get; init; }
    public required string Action { get; init; }
    public string? CorrectedValue { get; init; }
    public string? CorrectedUnit { get; init; }
    public string? Reason { get; init; }
    public Guid ActorId { get; init; }
    public DateTimeOffset DecidedAt { get; init; }

    /// <summary>Return the public decision without the internal replay fingerprint.</summary>
    internal ReviewDecision View() => new(Version, OperationId, Action, CorrectedValue, CorrectedUnit, Reason, ActorId, DecidedAt);
}
