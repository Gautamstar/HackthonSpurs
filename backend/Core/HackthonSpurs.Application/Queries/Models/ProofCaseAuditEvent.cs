namespace HackthonSpurs.Application.Queries;

/// <summary>Show one immutable, attributed case action with its rationale and journal event reference.</summary>
public sealed record ProofCaseAuditEvent(Guid OperationId, Guid EventId, string Action, Guid ActorId,
    string Reason, DateTimeOffset RecordedAt);
