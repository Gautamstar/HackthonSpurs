namespace HackthonSpurs.Application.Processing;

/// <summary>Persist provisional projections separately from immutable readings and review decisions.</summary>
public interface IObservationJobs
{
    /// <summary>Repair at most one batch of missing runs, respecting cancellationToken.</summary>
    Task SeedMissingAsync(CancellationToken cancellationToken);

    /// <summary>Lease one versioned source publication, respecting cancellationToken.</summary>
    Task<ObservationClaim?> ClaimAsync(CancellationToken cancellationToken);

    /// <summary>Save completion only for the still-owned claim and unchanged source; respect cancellationToken.</summary>
    Task<bool> FinishAsync(ObservationClaim claim, ObservationCompletion completion, CancellationToken cancellationToken);
}
