namespace HackthonSpurs.Application.Commands;

/// <summary>The client's desired decision, without a client-supplied actor or source citation.</summary>
public sealed record ReviewDecisionInput(Guid OperationId, int ExpectedVersion, string? Action,
    string? CorrectedValue, string? CorrectedUnit, string? Reason);
