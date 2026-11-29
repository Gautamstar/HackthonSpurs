using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Application.Commands;

/// <summary>Persist exact scope pins and an append-only case journal around the existing product transaction.</summary>
public interface IProofCaseWriter
{
    /// <summary>Serialize the operation UUID across all scoped actions and targets.</summary>
    Task LockOperationAsync(Guid operationId, CancellationToken ct);

    /// <summary>Lock the selected registered line by exact ID before locking receipts, including scoped lines.</summary>
    Task<bool> LockTargetAsync(Guid id, CancellationToken ct);

    /// <summary>Find a successfully appended immutable operation receipt by its workspace-wide scoped key.</summary>
    Task<ProductStored<ProofCaseEvent>?> FindAsync(Guid operationId, CancellationToken ct);

    /// <summary>Resolve or establish an exact scope from row and its conservatively verified native identity.</summary>
    Task<Guid?> EnsureScopeAsync(ApplicabilityRow row, ApplicabilityTrackerScope scope, CancellationToken ct);

    /// <summary>Persist line for the exact scope and row key, with the canonical action fingerprint.</summary>
    Task<bool> InsertScopedAsync(ProductLine line, Guid scopeId, string rowKey, string fingerprint, CancellationToken ct);

    /// <summary>Bind only legacy line's previously null scope columns; never change its payload.</summary>
    Task<bool> BindLegacyAsync(Guid lineId, Guid scopeId, string rowKey, CancellationToken ct);

    /// <summary>Append a renewal child with the exact original hash and physical row key of parentId.</summary>
    Task<bool> AppendRenewalAsync(Guid lineId, ProductLink link, Guid parentId, string fingerprint, CancellationToken ct);

    /// <summary>Save the immutable scope operation result, recognized actor, reason and canonical fingerprint.</summary>
    Task JournalAsync(ProofCaseEvent saved, Guid actor, string reason, string fingerprint, CancellationToken ct);
}
