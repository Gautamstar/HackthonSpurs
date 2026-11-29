using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Fence a scoped origin decision against other cited origin evidence without granting that evidence authority.</summary>
internal static class ProductOriginIntegrity
{
    /// <summary>Identify fields with cross-origin documentary meaning, outside HS comparisons.</summary>
    internal static bool IsOrigin(string field) => field is CandidateFields.DeclaredOrigin or CandidateFields.ManufacturingOrigin;

    /// <summary>Bind scoped comparisons to the other field once its linked documentary evidence has a review head.</summary>
    internal static ProductComparison[] Bind(ProductLine line, ProductComparison[] comparisons, IReadOnlyList<ProductLinkedRow> links)
    {
        if (line.Scope is null) return comparisons;
        var origins = comparisons.Where(item => IsOrigin(item.Field)).ToArray();
        return comparisons.Select(item =>
        {
            if (!IsOrigin(item.Field)) return item;
            var other = origins.Single(opposite => opposite.Field != item.Field);
            if (!HasReviewedOrigin(links, other.Field, line.Source?.DocumentId)) return item;
            var revision = ProductProofDigest.Of(new { item.Field, local = item.Revision, opposingOrigin = other.Revision });
            var latest = item.History.LastOrDefault();
            return item with
            {
                Revision = revision,
                Decision = latest?.Revision == revision ? latest : null,
                OpposingOriginDecisionStale = latest is not null && latest.Revision != revision
            };
        }).ToArray();
    }

    /// <summary>Find scopes whose own exact linked physical declaration has independently reviewed and contrary countries.</summary>
    internal static HashSet<Guid> ConflictedRows(IReadOnlyList<ProductLinkedRow> links, IReadOnlyList<ProductComparison> comparisons)
    {
        var sources = comparisons.Where(item => IsOrigin(item.Field)).SelectMany(item => item.Sources)
            .Where(source => source.EligibleForReliance).ToLookup(source => source.LinkId);
        return links.Where(link => link.Link.Location is not null && link.Link.Active)
            .GroupBy(link => (link.Link.Source.DocumentId, link.Link.Location))
            .Where(row => row.SelectMany(link => sources[link.Link.Id])
                .Select(source => source.Value).Distinct(StringComparer.Ordinal).Take(2).Count() > 1)
            .SelectMany(row => row.Select(link => link.Link.Id)).ToHashSet();
    }

    /// <summary>Recognize exact active linked documentary claims, including a later rejection which must not restore an old digest.</summary>
    private static bool HasReviewedOrigin(IReadOnlyList<ProductLinkedRow> links, string field, Guid? bomId) => links.Any(link =>
        link.Link.Active && link.Link.Source.DocumentId != bomId && !link.Link.UniquePartHsOnly &&
        (!link.Link.ReviewedBlanketSupplier || field == CandidateFields.DeclaredOrigin) &&
        link.Metadata.DocumentType is ProductWire.OriginCertificate or ProductWire.SupplierDeclaration &&
        link.Row?.Claims.Any(claim => claim.Source.Assertion.Field == field && claim.Head is not null) == true);
}
