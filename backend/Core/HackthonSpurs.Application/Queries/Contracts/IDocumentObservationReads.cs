namespace HackthonSpurs.Application.Queries;

/// <summary>Inspect the current observed publication without dispatching or modifying work.</summary>
public interface IDocumentObservationReads
{
    /// <summary>Read a bounded page for receipt id after an exclusive physical ordinal, or only the supplied row key.</summary>
    Task<DocumentObservationPage?> ReadAsync(Guid id, int after, int limit, string? rowKey, CancellationToken ct);
}
