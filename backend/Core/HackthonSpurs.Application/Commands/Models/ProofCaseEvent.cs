namespace HackthonSpurs.Application.Commands;

/// <summary>Return the immutable action reference and exact target, including on a byte-equivalent authorized retry.</summary>
public sealed record ProofCaseEvent(string Action, Guid OperationId, Guid EventId, Guid LineId);
