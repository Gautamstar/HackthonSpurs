using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Resolve one complete physical source row, never a collection of hand-picked page claims.</summary>
/// <param name="sources">The current, bounded candidate projection reader.</param>
/// <param name="reviews">Current receipt review heads, not historical guesses.</param>
public sealed class ProductReviewRows(ReviewSources sources, ICandidateReviewReads reviews)
{
    /// <summary>Load the exact source row, optionally rechecking approval versions and binding its technical publication.</summary>
    internal async Task<ReviewResult<ProductReviewedRow>> GetAsync(ProductSourceRef reference, bool checkVersion,
        CancellationToken ct, bool includeFingerprint = false)
    {
        var lookup = await sources.LoadAsync(reference.DocumentId, ct, includeFingerprint);
        if (lookup.Value is not { } projection) return new(Error: lookup.Error);

        var selected = reference.Assertions.ToDictionary(item => item.AssertionId, StringComparer.Ordinal);
        ProductSourceLocation? location = null;
        var matched = new HashSet<string>(StringComparer.Ordinal);
        for (int index = 0; index < projection.Assertions.Count; index++)
        {
            ct.ThrowIfCancellationRequested();
            if (Location(projection, index) is not { } where) continue;
            var source = ReviewSources.At(projection, index);
            if (!selected.ContainsKey(source.Target.AssertionId)) continue;
            if (location is not null && where != location)
                return new(Error: Errors.ProductSourceUnconfirmed);
            location = where;
            matched.Add(source.Target.AssertionId);
            if (matched.Count == selected.Count) break;
        }
        if (location is null || matched.Count != selected.Count) return new(Error: Errors.ProductSourceUnconfirmed);

        if (projection.ExtensionOmitted) return new(Error: Errors.ProductSourceUnconfirmed);
        var selectedContext = location.Page is { } page && location.FragmentOrdinal is { } fragment &&
            location.HeaderLine is { } header && location.RowLine is { } line
                ? new CandidateRowContext(page, fragment, header, line, location.Geometry) : null;
        List<ReviewSource> row = [];
        List<ReviewSource> metadata = [];
        for (int index = 0; index < projection.Assertions.Count; index++)
        {
            ct.ThrowIfCancellationRequested();
            var where = Location(projection, index);
            if (where == location) row.Add(ReviewSources.At(projection, index));
            else if (where is null && selectedContext is not null &&
                CandidateMetadata.IsMetadata(projection.Assertions[index].Field) && projection.IsDocumentHeaderAt(index, selectedContext))
                metadata.Add(ReviewSources.At(projection, index));
            if (row.Count + metadata.Count > Policy.MaxProductRowClaims) return new(Error: Errors.ProductSourceUnconfirmed);
        }

        var latest = await reviews.GetLatestAsync(reference.DocumentId,
            row.Concat(metadata).Select(item => item.Target.AssertionId).ToArray(), ct);
        if (checkVersion && reference.Assertions.Any(item => !latest.TryGetValue(item.AssertionId, out var head) ||
            head.Version != item.Version || !ProductProofRules.Approved(head)))
            return new(Error: Errors.ProductVersionConflict);
        return new(new(location, row.Select(WithHead).ToArray(), metadata.Select(WithHead).ToArray(),
            selectedContext is not null && projection.HasUnboundCertificateFor(selectedContext),
            projection.Assertions.Any(CandidateMetadata.IsCertificateObservation))
        {
            SourceFingerprint = projection.SourceFingerprint
        });

        // Combine source and current human review without changing the extraction.
        ProductReviewedClaim WithHead(ReviewSource source) => new(source, latest.GetValueOrDefault(source.Target.AssertionId));
    }

    /// <summary>Resolve old review IDs for observed only when one complete independently located candidate row matches.</summary>
    internal async Task<ProductReviewedRow?> LocatedAsync(ApplicabilityRow observed, CancellationToken ct)
    {
        var loaded = await sources.LoadAsync(observed.Reference.DocumentId, ct);
        if (loaded.Value is not { ExtensionOmitted: false } projection) return null;
        ProductSourceLocation? found = null;
        ReviewSource? anchor = null;
        for (int index = 0; index < projection.Assertions.Count; index++)
        {
            ct.ThrowIfCancellationRequested();
            var assertion = projection.Assertions[index];
            if (!OcrTableCandidates.IsAnchor(assertion.Field) || Location(projection, index) is not { } location ||
                !ApplicabilityProvenance.Matches(observed, location, [assertion])) continue;
            if (found is not null && found != location) return null;
            found = location;
            anchor ??= ReviewSources.At(projection, index);
        }
        if (anchor is null) return null;
        var reference = new ProductSourceRef(observed.Reference.DocumentId, [new(anchor.Target.AssertionId, 1)]);
        return (await GetAsync(reference, false, ct)).Value;
    }

    /// <summary>Read complete physical grouping from extractor provenance, not page equality or matching values.</summary>
    private static ProductSourceLocation? Location(CandidateProjection projection, int ordinal)
    {
        if (projection.WorkbookRowAt(ordinal) is { } row)
            return new(Sheet: row.Sheet, HeaderRow: row.HeaderRow, FirstColumn: row.FirstColumn, Row: row.Row);
        return projection.Assertions[ordinal].RowContext is { } page
            ? new(Page: page.Page, FragmentOrdinal: page.FragmentOrdinal, HeaderLine: page.HeaderLine, RowLine: page.RowLine,
                Geometry: page.Geometry)
            : null;
    }
}
