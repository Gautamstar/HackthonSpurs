namespace HackthonSpurs.Application.Queries;

/// <summary>Read saved decisions independently of command-side coordination.</summary>
public interface ICandidateReviewReads
{
    /// <summary>Get only the latest decision for each requested assertion ID of documentId, with ct for cancellation.</summary>
    Task<IReadOnlyDictionary<string, ReviewDecision>> GetLatestAsync(Guid documentId, IReadOnlyList<string> assertionIds,
        CancellationToken ct);

    /// <summary>Read the original stored target and at most limit events after afterVersion, with ct for cancellation.</summary>
    Task<ReviewDetail?> GetSavedAsync(ReviewTarget target, int afterVersion, int limit, CancellationToken ct);
}
