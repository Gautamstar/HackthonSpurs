namespace HackthonSpurs.Application.Commands;

/// <summary>Acknowledge the immutable version allocated to this operation, not the latest target.</summary>
public sealed record WorkContinuationReceipt(int Version);
