namespace HackthonSpurs.Application.Queries;

/// <summary>Identify one assertion within its original receipt, never a product or cross-document field.</summary>
public readonly record struct ReviewTarget(Guid DocumentId, string AssertionId);
