using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Compare one reviewed HS or origin basis and invalidate former reliance when any relevant operand changes.</summary>
internal static class ProductComparisons
{
    /// <summary>Build one field against the active baseline and linked rows at today, preserving recent historical decisions.</summary>
    internal static ProductComparison Build(string field, DateOnly today, ProductIdentity identity,
        bool baselineActive, IReadOnlyList<ProductValue> baseline,
        ProductReviewedRow? baselineRow, IReadOnlyList<ProductLinkedRow> links, IReadOnlyList<ProductRelianceDecision> history)
    {
        var expected = baseline.SingleOrDefault(item => item.Field == field);
        string? baselineRestriction = BaselineRestriction(field, today, expected, baselineRow);
        var sources = links.Where(item => item.Link.Active && item.Row is not null)
            .SelectMany(link => Sources(field, today, link)).ToArray();
        var contributorIds = sources.Where(Comparable).Select(source => source.LinkId).ToHashSet();
        if (ProductProofRules.HasScopeConflict(identity, links.Where(link => contributorIds.Contains(link.Link.Id)).Select(link => link.Row!)))
            sources = sources.Select(source => Comparable(source) ? source with
            {
                EligibleForReliance = false, Restriction = ProductWire.SourceScopeConflict
            } : source).ToArray();
        var comparable = sources.Where(Comparable).ToArray();
        var values = comparable.Select(item => ProductProofRules.Comparable(field, item.Value));
        bool hasBaseline = expected is not null && Comparable(baselineRestriction);
        if (hasBaseline) values = values.Append(ProductProofRules.Comparable(field, expected!.Value));
        var independent = comparable.Select(item => item.DocumentId).Distinct().Take(2).Count();
        var status = (hasBaseline ? independent >= 1 : independent >= 2)
            ? values.Distinct(StringComparer.Ordinal).Take(2).Count() > 1 ? ProductWire.Conflict : ProductWire.Match
            : ProductWire.Insufficient;

        var revision = ProductProofDigest.Of(new
        {
            field, baselineActive, expected, baselineRestriction, sources,
            baselineHeads = Heads(field, baselineRow),
            links = links.Select(item => new { item.Link.Id, item.Link.Active, item.Metadata, heads = Heads(field, item.Row) })
        });
        var earlier = history.Where(item => item.Field == field).OrderBy(item => item.Version).ToArray();
        var latest = earlier.LastOrDefault();
        return new(field, status, revision, expected, sources, latest?.Revision == revision ? latest : null, earlier,
            expected is not null && baselineRestriction is null, baselineRestriction);
    }

    /// <summary>Identify sources that may participate in an indicative comparison, even without reliance eligibility.</summary>
    private static bool Comparable(ProductComparisonSource source) => Comparable(source.Restriction);

    /// <summary>Keep uncited references and unknown origin qualification indicative while excluding incompatible bases.</summary>
    private static bool Comparable(string? restriction) => restriction is not (
        ProductWire.HsBasisUnconfirmed or ProductWire.SourceExpired or ProductWire.MetadataConflict or
        ProductWire.SourceNotCurrent or ProductWire.SourceScopeConflict);

    /// <summary>Recognize the shared international HS six-digit basis; longer local schedules are not inferred.</summary>
    private static bool SameBasis(string field, string value) =>
        field != CandidateFields.SuggestedHs || ProductProofRules.Comparable(field, value).Length == Policy.ProductHsDigits;

    /// <summary>Allow reliance on a baseline value only when its current cited row qualifies on this field basis today.</summary>
    private static string? BaselineRestriction(string field, DateOnly today, ProductValue? value, ProductReviewedRow? row) =>
        value is null ? null :
        !SameBasis(field, value.Value) ? ProductWire.HsBasisUnconfirmed :
        row is null || value.Source is null ? ProductWire.ManualBaselineUncited :
        ProductSourceQualifications.Restriction(field, ProductSourceQualifications.Metadata(row), today);

    /// <summary>Evaluate the field basis and source qualification for a linked value at today.</summary>
    private static string? Restriction(string field, DateOnly today, string value, ProductSourceMetadata metadata) =>
        SameBasis(field, value) ? ProductSourceQualifications.Restriction(field, metadata, today) : ProductWire.HsBasisUnconfirmed;

    /// <summary>Expose current claim proofs from an active link, tagging independently qualified reliance restrictions.</summary>
    private static IEnumerable<ProductComparisonSource> Sources(string field, DateOnly today, ProductLinkedRow linked)
    {
        if (linked.Link.UniquePartHsOnly && field != CandidateFields.SuggestedHs) yield break;
        if (linked.Link.ReviewedBlanketSupplier && field != CandidateFields.DeclaredOrigin) yield break;
        foreach (var claim in linked.Row!.Claims.Where(item => item.Source.Assertion.Field == field))
        {
            if (ProductProofRules.Value(claim) is not { } value) continue;
            string? restriction = Restriction(field, today, value.Value, linked.Metadata);
            yield return new(linked.Link.Id, linked.Link.Source.DocumentId, value.AssertionId!, value.Version!.Value,
                value.Value, value.Unit, value.Source!, restriction is null, restriction, claim.Head!.ActorId, claim.Head.DecidedAt,
                ProductSourceQualifications.Certificate(linked.Metadata, today, active: true));
        }
    }

    /// <summary>Fingerprint identity, qualification and relevant value head versions, including rejected or missing decisions.</summary>
    private static IEnumerable<ProductAssertionRef>? Heads(string field, ProductReviewedRow? row) =>
        row?.Claims.Concat(row.Metadata).Where(claim => claim.Source.Assertion.Field == field ||
                CandidateMetadata.IsMetadata(claim.Source.Assertion.Field) ||
                claim.Source.Assertion.Field is CandidateFields.ProductId or CandidateFields.LineId or CandidateFields.PartId
                    or CandidateFields.LotId or CandidateFields.SupplierId)
            // A newly readable unreviewed native start never mints a positive approval or an unrelated digest change.
            .Where(claim => row.Location.Sheet is null || claim.Source.Assertion.Field != CandidateFields.ValidFrom || claim.Head is not null)
            .Select(claim => new ProductAssertionRef(claim.Source.Target.AssertionId, claim.Head?.Version ?? 0));
}
