namespace HackthonSpurs.Application.Queries;

/// <summary>Read the operator switch independently of the host flag.</summary>
public interface IProofCaseAvailability
{
    /// <summary>Report whether the validated database-only switch is recorded.</summary>
    Task<bool> SwitchedAsync(CancellationToken ct);

    /// <summary>Read a bounded recent action history for exact lineId, including one truncation probe when requested.</summary>
    Task<IReadOnlyList<ProofCaseAuditEvent>> RecentAsync(Guid lineId, int limit, CancellationToken ct);
}
