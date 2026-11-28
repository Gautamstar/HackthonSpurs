using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Application.Commands;

/// <summary>An append request against one observed comparison revision and decision ledger version.</summary>
public sealed record ProductRelianceInput(Guid OperationId, string Field, string Revision, int ExpectedVersion,
    string Action, string Reason, string? AssertionId);
