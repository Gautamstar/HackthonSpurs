namespace HackthonSpurs.Application.Queries;

/// <summary>Inspect durable private observations, approvals and associations without creating evidence.</summary>
public interface IApplicabilityReads
{
    /// <summary>Locate the exact version-current row identified by receiptId and rowKey.</summary>
    Task<ApplicabilityRow?> RowAsync(Guid receiptId, string rowKey, CancellationToken ct);

    /// <summary>Report whether a terminal version-current projection exists for receiptId.</summary>
    Task<bool> ReadyAsync(Guid receiptId, CancellationToken ct);

    /// <summary>Find one bounded batch in the opposing kind using independently observable exact competing keys.</summary>
    Task<IReadOnlyList<ApplicabilityRow>> CandidatesAsync(ApplicabilityIdentity keys, ApplicabilityReference source, string targetKind, int limit,
        CancellationToken ct);

    /// <summary>Locate observation rows physically overlapping location in receiptId, without deciding identity.</summary>
    Task<IReadOnlyList<ApplicabilityRow>> PhysicalAsync(Guid receiptId, ProductSourceLocation location, int limit, CancellationToken ct);

    /// <summary>Read stored links to baseline id within the given limit.</summary>
    Task<IReadOnlyList<ApplicabilityLink>> ForLineAsync(Guid id, int limit, CancellationToken ct);

    /// <summary>Read stored links at the physical place of source without assuming that overlapping workbook columns belong together.</summary>
    Task<IReadOnlyList<ApplicabilityLink>> ForSourceAsync(ApplicabilityReference source, int limit, CancellationToken ct);

    /// <summary>Load exact saved original assertions for reference, independent of their current review heads.</summary>
    Task<IReadOnlyList<CandidateAssertion>> SavedAssertionsAsync(ProductSourceRef reference, CancellationToken ct);
}
