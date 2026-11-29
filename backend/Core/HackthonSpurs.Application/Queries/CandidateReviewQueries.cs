using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Combine source projections and stored review events without creating or changing either.</summary>
/// <param name="sources">Candidate sources for the requested receipt.</param>
/// <param name="reads">Independent read-only history adapter.</param>
public sealed class CandidateReviewQueries(ReviewSources sources, ICandidateReviewReads reads)
{
    /// <summary>Get up to limit review summaries for documentId starting at ordinal offset, with ct for cancellation.</summary>
    public async Task<ReviewResult<ReviewPage>> ListAsync(Guid documentId, int offset, int limit, CancellationToken ct)
    {
        if (offset is < 0 or > Policy.MaxCandidateAssertions || limit is < 1 or > Policy.MaxReviewPage)
            return new(Error: Errors.InvalidReviewRequest);
        var lookup = await sources.LoadAsync(documentId, ct);
        if (lookup.Value is not { } projection) return new(Error: lookup.Error);
        int end = Math.Min(offset + limit, projection.Assertions.Count);
        var page = new List<ReviewSource>();
        for (int ordinal = offset; ordinal < end; ordinal++)
        {
            ct.ThrowIfCancellationRequested();
            page.Add(ReviewSources.At(projection, ordinal));
        }
        if (page.Count == 0) return new(new(documentId, projection.Version, [], null, projection.ExtensionOmitted));

        var decisions = await reads.GetLatestAsync(documentId, page.Select(source => source.Target.AssertionId).ToArray(), ct);
        var items = page.Select((source, index) =>
        {
            var decision = decisions.GetValueOrDefault(source.Target.AssertionId);
            var workbook = projection.WorkbookRowAt(offset + index);
            ProductSourceLocation? location = workbook is null ? null :
                new(Sheet: workbook.Sheet, HeaderRow: workbook.HeaderRow, FirstColumn: workbook.FirstColumn, Row: workbook.Row);
            return new ReviewSummary(source.Target.AssertionId, source.Assertion, decision?.Version ?? 0, decision, location);
        }).ToArray();
        return new(new(documentId, projection.Version, items, end < projection.Assertions.Count ? end : null, projection.ExtensionOmitted));
    }

    /// <summary>Read a saved snapshot or an unreviewed current target and up to limit events after afterVersion.</summary>
    public async Task<ReviewResult<ReviewDetail>> DetailAsync(ReviewTarget target, int afterVersion, int limit, CancellationToken ct)
    {
        if (afterVersion < 0 || limit is < 1 or > Policy.MaxReviewPage)
            return new(Error: Errors.InvalidReviewRequest);
        var saved = await reads.GetSavedAsync(target, afterVersion, limit, ct);
        if (saved is not null) return new(saved);
        var lookup = await sources.FindAsync(target, ct);
        if (lookup.Value is not { } source) return new(Error: lookup.Error);
        return new(new(target.DocumentId, target.AssertionId, source.ProjectionVersion, source.Assertion, 0, null, [], null));
    }
}
