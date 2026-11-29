namespace HackthonSpurs.Application.Queries;

public interface IEvidenceDirectoryReads
{
    /// <summary>Filter the selected workspace collection globally and read one ordered page without mutating any record.</summary>
    /// <param name="filter">Validated collection, limits, grouping and order.</param>
    /// <param name="after">Optional opaque physical record anchor from the same query context.</param>
    /// <param name="ct">Cancellation for the read.</param>
    Task<EvidenceDirectoryPage> ListAsync(EvidenceDirectoryFilter filter, string? after, CancellationToken ct);
}
