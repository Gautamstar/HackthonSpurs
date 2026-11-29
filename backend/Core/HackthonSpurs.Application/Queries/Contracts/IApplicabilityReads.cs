namespace HackthonSpurs.Application.Queries;

/// <summary>Inspect durable private observations, approvals and associations without creating evidence.</summary>
public interface IApplicabilityReads
{
    /// <summary>Locate the exact version-current row identified by receiptId and rowKey.</summary>
    Task<ApplicabilityRow?> RowAsync(Guid receiptId, string rowKey, CancellationToken ct);

    /// <summary>Report whether a terminal version-current projection exists for receiptId.</summary>
    Task<bool> ReadyAsync(Guid receiptId, CancellationToken ct);

    /// <summary>Read a bounded link window and an independently bounded distinct unrecorded suggestion window.</summary>
    /// <param name="keys">Exact observed source identifiers for matching possible counterparts.</param>
    /// <param name="source">Exact projected receipt and row identity.</param>
    /// <param name="targetKind">Opposing candidate kind, or null when a candidate lookup is not supported.</param>
    /// <param name="baselineId">Exact already-resolved proof line for input-side history, when present.</param>
    /// <param name="reverse">Whether to read history from the evidence side, matching saved assertions on source.</param>
    /// <param name="limit">Maximum rows to return independently from each side, including a truncation probe.</param>
    /// <param name="ct">Cancellation for this read.</param>
    Task<ApplicabilityWindow> WindowAsync(ApplicabilityIdentity keys, ApplicabilityReference source, string? targetKind,
        Guid? baselineId, bool reverse, int limit, CancellationToken ct);

    /// <summary>Locate observation rows physically overlapping location in receiptId, without deciding identity.</summary>
    Task<IReadOnlyList<ApplicabilityRow>> PhysicalAsync(Guid receiptId, ProductSourceLocation location, int limit, CancellationToken ct);

    /// <summary>Load exact saved original assertions for reference, independent of their current review heads.</summary>
    Task<IReadOnlyList<CandidateAssertion>> SavedAssertionsAsync(ProductSourceRef reference, CancellationToken ct);
}
