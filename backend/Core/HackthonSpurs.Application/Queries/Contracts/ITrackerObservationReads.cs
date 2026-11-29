namespace HackthonSpurs.Application.Queries;

/// <summary>Resolve tracker navigation independently from documentary proof and value arithmetic.</summary>
public interface ITrackerObservationReads
{
    /// <summary>Read all securely matched material references for batch in the caller's existing consistent snapshot.</summary>
    Task<IReadOnlyList<TrackerObservationMatch>> MatchAsync(TrackerObservationBatch batch, CancellationToken ct);
}
