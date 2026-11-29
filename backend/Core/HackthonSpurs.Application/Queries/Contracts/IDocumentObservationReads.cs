namespace HackthonSpurs.Application.Queries;

/// <summary>Inspect the current observed publication without dispatching or modifying work.</summary>
public interface IDocumentObservationReads
{
    /// <summary>Read a bounded page or one exact row for id; a supplied fingerprint must match the same current snapshot.</summary>
    Task<DocumentObservationPage?> ReadAsync(Guid id, int after, int limit, string? rowKey, CancellationToken ct, string? fingerprint = null);
}
