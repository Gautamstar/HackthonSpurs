using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Application.Commands;

/// <summary>Commit a source snapshot and its human decision atomically, without editing the technical result.</summary>
public interface ICandidateReviewWriter
{
    /// <summary>Find an existing operationId on target, with ct for cancellation, before resolving the source again.</summary>
    Task<ReviewReplay?> FindOperationAsync(ReviewTarget target, Guid operationId, CancellationToken ct);

    /// <summary>Append write with version and operation checks in one transaction, with ct for cancellation.</summary>
    Task<ReviewResult<ReviewDecision>> AppendAsync(ReviewWrite write, CancellationToken ct);
}
