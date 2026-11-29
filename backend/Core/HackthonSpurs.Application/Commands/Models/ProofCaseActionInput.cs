using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Application.Commands;

/// <summary>Carry exactly one explicit intent and the selected pinned evidence or comparison operands.</summary>
public sealed record ProofCaseActionInput(string CaseId, string ExpectedDigest, Guid OperationId, string Reason,
    string Action, IReadOnlyList<ProductAssertionRef>? Assertions = null, Guid? LegacyLineId = null, Guid? LinkId = null,
    string? Field = null, string? Revision = null, int? ExpectedVersion = null, string? Decision = null, string? AssertionId = null);
