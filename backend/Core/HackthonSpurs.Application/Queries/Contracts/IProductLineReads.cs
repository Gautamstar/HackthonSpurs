namespace HackthonSpurs.Application.Queries;

/// <summary>Read bounded private product baselines, association ledgers and reliance decisions.</summary>
public interface IProductLineReads
{
    /// <summary>Read a consistent snapshot across independently queried ledgers and review heads.</summary>
    Task<T> ReadSnapshotAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken ct);

    /// <summary>Read a sorted page of baseline rows starting at offset and bounded by limit.</summary>
    Task<IReadOnlyList<ProductLine>> ListAsync(int offset, int limit, CancellationToken ct);

    /// <summary>Find the immutable baseline for id, or return null.</summary>
    Task<ProductLine?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>Find selected private lines anchored to bomReceiptId for productKey and the bounded, observed lineIds.</summary>
    Task<IReadOnlyList<ProductLine>> ForBomAsync(string productKey, Guid bomReceiptId,
        IReadOnlyList<string> lineIds, CancellationToken ct);

    /// <summary>Check that partId names exactly one private reference, including case variants.</summary>
    Task<bool> UniquePartAsync(string partId, CancellationToken ct);

    /// <summary>Read all admitted association rows for id within the product link budget.</summary>
    Task<IReadOnlyList<ProductLink>> LinksAsync(Guid id, CancellationToken ct);

    /// <summary>Read the most recent decisions for each comparable field on id.</summary>
    Task<IReadOnlyList<ProductRelianceDecision>> DecisionsAsync(Guid id, CancellationToken ct);

    /// <summary>Read decisions for field on id after version after, within the requested limit.</summary>
    Task<IReadOnlyList<ProductRelianceDecision>> HistoryAsync(Guid id, string field, int after, int limit, CancellationToken ct);

    /// <summary>Return the original receipt's saved content digest for documentId.</summary>
    Task<string?> ReceiptHashAsync(Guid documentId, CancellationToken ct);
}
