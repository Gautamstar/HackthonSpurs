using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Fence tracker documentary coverage by the recorded authority, separately from current product comparisons.</summary>
internal static class TrackerOriginAuthority
{
    /// <summary>Evaluate every currently compared origin claim against its own link, pinned approvals and qualification basis.</summary>
    internal static IReadOnlyList<TrackerOriginAuthorization> Read(ProductLine line, ProductReviewedRow? baseline,
        IReadOnlyList<ProductLinkedRow> links, IReadOnlyList<ProductComparison> comparisons, DateOnly today)
    {
        var qualified = links.ToDictionary(link => link.Link.Id, link => ForLink(line, baseline, link));
        HashSet<Guid> conflicted = line.Scope is not null ? ProductOriginIntegrity.ConflictedRows(links, comparisons) : [];
        var predecessors = links.Select(link => link.Link.RenewedFrom).OfType<Guid>().ToHashSet();
        return comparisons.Where(item => item.Field is CandidateFields.DeclaredOrigin or CandidateFields.ManufacturingOrigin)
            .SelectMany(comparison => comparison.Sources.Select(claim =>
            {
                var link = qualified[claim.LinkId];
                string? restriction = conflicted.Contains(claim.LinkId) ? TrackerWire.OriginConflict :
                    predecessors.Contains(claim.LinkId) ? ApplicabilityWire.SourceVersionChanged :
                    !link.Pins.Any(pin => pin.AssertionId == claim.AssertionId)
                    ? TrackerWire.OriginUnlinked
                    : link.Row is null || !link.Pins.Contains(new(claim.AssertionId, claim.Version))
                        ? ApplicabilityWire.SourceVersionChanged
                        : !claim.EligibleForReliance ? claim.Restriction ?? TrackerWire.OriginProofUnavailable
                        : ProductSourceQualifications.Restriction(comparison.Field, ProductSourceQualifications.Metadata(link.Row), today);
                return new TrackerOriginAuthorization(claim.LinkId, claim.AssertionId, claim.Version,
                    restriction is null, restriction);
            })).ToArray();
    }

    /// <summary>Mask later unselected approvals and refuse a linkage if any original pin no longer has its approved version.</summary>
    private static (IReadOnlyList<ProductAssertionRef> Pins, ProductReviewedRow? Row) ForLink(ProductLine line,
        ProductReviewedRow? baseline, ProductLinkedRow linked)
    {
        var pins = linked.Link.Source.Assertions;
        if (line.Source is not { } baselineRef || baseline is null || !linked.Link.Active || linked.Row is not { } row ||
            pins.Count == 0 || !Current(pins, row.Claims) ||
            linked.Link.QualificationAssertions is { } selected && !Current(selected, row.Metadata)) return (pins, null);

        var anchored = baseline with { Claims = Pinned(baselineRef.Assertions, baseline.Claims) };
        if (!ProductProofRules.CoversIdentity(line.Identity, anchored, baselineRef, workbook: true)) return (pins, null);

        var authorized = row with
        {
            Claims = Pinned(pins, row.Claims),
            // Legacy selected refs only support physical row claims. A separately located, bound header may qualify that
            // row only when its review strictly predates the link. A tied timestamp does not prove prior approval.
            Metadata = row.Metadata.Select(claim => claim.Head is { } head &&
                (linked.Link.QualificationAssertions is { } cited
                    ? cited.Contains(new(claim.Source.Target.AssertionId, head.Version))
                    : head.DecidedAt < linked.Link.CreatedAt)
                ? claim : claim with { Head = null }).ToArray()
        };
        if (!linked.Link.ReviewedBlanketSupplier && !linked.Link.UniquePartHsOnly &&
            !ProductProofRules.CoversIdentity(line.Identity, authorized, linked.Link.Source, workbook: false))
            return (pins, null);
        return (pins, authorized);
    }

    /// <summary>Verify all selected pins have the exact approved version on the same physical row.</summary>
    private static bool Current(IReadOnlyList<ProductAssertionRef> pins, IReadOnlyList<ProductReviewedClaim> claims)
    {
        var heads = claims.Select(ProductProofRules.Value).OfType<ProductValue>()
            .Select(value => new ProductAssertionRef(value.AssertionId!, value.Version!.Value)).ToHashSet();
        return pins.All(heads.Contains);
    }

    /// <summary>Preserve unselected literal observations for disagreement checks, but remove any independent approval power.</summary>
    private static ProductReviewedClaim[] Pinned(IReadOnlyList<ProductAssertionRef> pins,
        IReadOnlyList<ProductReviewedClaim> claims)
    {
        var selected = pins.ToHashSet();
        return claims.Select(claim => claim.Head is { } head &&
            selected.Contains(new(claim.Source.Target.AssertionId, head.Version)) ? claim : claim with { Head = null }).ToArray();
    }
}
