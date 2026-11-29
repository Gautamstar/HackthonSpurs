namespace HackthonSpurs.Application.Commands;

/// <summary>Keep deployment opt-in separate from proof state and the database's recorded switch.</summary>
public sealed record ProofCaseSettings(bool ScopedWritesEnabled);
