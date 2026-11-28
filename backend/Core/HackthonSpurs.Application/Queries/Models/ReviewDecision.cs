namespace HackthonSpurs.Application.Queries;

/// <summary>One immutable human decision; corrected values are separate from the cited source.</summary>
public sealed record ReviewDecision(int Version, Guid OperationId, string Action, string? CorrectedValue,
    string? CorrectedUnit, string? Reason, Guid ActorId, DateTimeOffset DecidedAt);
