using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Revalidate an exact work target against current private evidence, without changing evidence or decisions.</summary>
/// <param name="rows">Observed row reader with a check of the current technical publication hash.</param>
/// <param name="detail">Exact row issue codes from the durable provisional projection.</param>
/// <param name="sources">Current immutable legacy review identities and original citations.</param>
/// <param name="reviews">Latest versioned review decisions for a source.</param>
public sealed class WorkContinuationTargetResolver(IApplicabilityReads rows, IDocumentObservationReads detail,
    ReviewSources sources, ICandidateReviewReads reviews)
{
    /// <summary>Return the current server source fingerprint only when the exact target is still available.</summary>
    public async Task<string?> ResolveAsync(WorkContinuationTarget target, CancellationToken ct)
    {
        if (!WorkContinuationRules.Valid(target) || target.ProjectionVersion != ObservationQueue.Version) return null;
        var row = await rows.RowAsync(target.DocumentId, target.RowKey, ct);
        if (row is null || row.Reference.ProjectionVersion != target.ProjectionVersion ||
            row.Reference.DocumentId != target.DocumentId || row.Reference.RowKey != target.RowKey) return null;
        bool available = target.Kind switch
        {
            WorkContinuationWire.Row => row.Reference.Kind != ObservationWire.Header,
            WorkContinuationWire.Exception => await IsCurrentExceptionAsync(target, row, ct),
            WorkContinuationWire.Review => await IsPendingReviewAsync(target, row, ct),
            _ => false
        };
        return available ? row.Reference.SourceFingerprint : null;
    }

    /// <summary>Check that the selected issue still belongs to this exact observed row and current source.</summary>
    private async Task<bool> IsCurrentExceptionAsync(WorkContinuationTarget target, ApplicabilityRow row, CancellationToken ct)
    {
        var page = await detail.ReadAsync(target.DocumentId, 0, 1, target.RowKey, ct);
        return page is not null && page.DocumentId == target.DocumentId && page.ProjectionVersion == target.ProjectionVersion &&
            page.SourceFingerprint == row.Reference.SourceFingerprint && page.Items is [var exact] &&
            exact.RowKey == target.RowKey && exact.Issues.Contains(target.IssueCode!, StringComparer.Ordinal);
    }

    /// <summary>Require an exact located current assertion that is unreviewed or explicitly unresolved at the pinned version.</summary>
    private async Task<bool> IsPendingReviewAsync(WorkContinuationTarget target, ApplicabilityRow row, CancellationToken ct)
    {
        var assertion = target.AssertionId!;
        var found = await sources.FindAsync(new ReviewTarget(target.DocumentId, assertion), ct);
        if (found.Value is not { } source || !SameSourceRow(row, source.Assertion)) return false;
        var heads = await reviews.GetLatestAsync(target.DocumentId, [assertion], ct);
        return !heads.TryGetValue(assertion, out var head) ? target.AssertionVersion == 0 :
            head.Version == target.AssertionVersion && head.Action == ReviewLexicon.Unresolved;
    }

    /// <summary>Bind a review assertion to row's physical workbook value or exact OCR context, never just a label or page.</summary>
    private static bool SameSourceRow(ApplicabilityRow row, CandidateAssertion assertion)
    {
        var location = row.Reference.Locator;
        if (location.Kind == Wire.Cells && location.Sheet is not null && location.Row is not null)
            return row.Fields.SelectMany(field => field.Evidence).Any(observed =>
                observed.Locator.Kind == Wire.Cells && observed.Locator.Sheet == location.Sheet &&
                observed.Locator.Row == location.Row && observed.Locator.Range is not null &&
                assertion.Evidence.Any(original => original.Locator.Kind == Wire.Cells &&
                    original.Locator.Sheet == location.Sheet && original.Locator.Range == observed.Locator.Range &&
                    original.Excerpt == observed.Excerpt));
        return location.Kind == Wire.Page && assertion.RowContext is { } page && page.Page == location.Page &&
            page.FragmentOrdinal == location.Fragment && page.RowLine == (page.Geometry ? location.Row : location.Line);
    }
}
