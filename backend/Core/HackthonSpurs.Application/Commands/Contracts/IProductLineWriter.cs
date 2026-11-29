using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Application.Commands;

/// <summary>Private append-only mutation ports scoped to a single atomic write.</summary>
public interface IProductLineWriter
{
    /// <summary>Serialize reference creation and classification-only decisions for partId.</summary>
    Task LockPartAsync(string partId, CancellationToken ct);

    /// <summary>Run a command in one transaction and commit only its successful result.</summary>
    Task<ReviewResult<T>> InTransactionAsync<T>(Func<CancellationToken, Task<ReviewResult<T>>> command,
        CancellationToken ct) where T : class;

    /// <summary>Lock an existing product line by id to serialize writes to its ledgers.</summary>
    Task<bool> LockLineAsync(Guid id, CancellationToken ct);

    /// <summary>Lock receipt rows in deterministic order so their review heads remain stable through commit.</summary>
    Task LockReceiptsAsync(IEnumerable<Guid> documentIds, CancellationToken ct);

    /// <summary>Find the baseline previously created by operationId for safe retries.</summary>
    Task<ProductStored<ProductLine>?> FindCreateAsync(Guid operationId, CancellationToken ct);

    /// <summary>Insert the baseline unless its exact identity or operation already exists.</summary>
    Task<bool> InsertLineAsync(ProductLine line, string fingerprint, CancellationToken ct);

    /// <summary>Find an earlier association by line id and operationId.</summary>
    Task<ProductStored<ProductLink>?> FindLinkAsync(Guid id, Guid operationId, CancellationToken ct);

    /// <summary>Insert a source row association guarded against duplicate original content.</summary>
    Task<bool> InsertLinkAsync(Guid id, ProductLink link, string sourceHash, string rowKey,
        string fingerprint, CancellationToken ct);

    /// <summary>Find a prior reliance decision by line id and operationId.</summary>
    Task<ProductStored<ProductRelianceDecision>?> FindDecisionAsync(Guid id, Guid operationId, CancellationToken ct);

    /// <summary>Append one immutable reliance decision under the line lock.</summary>
    Task AppendDecisionAsync(Guid id, ProductRelianceDecision decision, string fingerprint, CancellationToken ct);
}
