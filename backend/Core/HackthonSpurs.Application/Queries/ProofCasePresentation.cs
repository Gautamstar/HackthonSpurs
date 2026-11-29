using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Build case display and fingerprints from observed evidence, not from selection names or a mutable case row.</summary>
internal static class ProofCasePresentation
{
    /// <summary>Translate one exact current case at asOf into display data and a concurrency fence.</summary>
    internal static ProofCaseView Project(ProofCaseSelector target, ProofCaseSelector? source, ApplicabilityRow row,
        ApplicabilityRow? counterpart, ProductReviewedRow? targetReviews, ProductReviewedRow? sourceReviews,
        string kind, ProductLine? line, ProductLineDetail? proof, bool enabled, DateTimeOffset asOf)
    {
        var left = Map(row, targetReviews);
        var right = counterpart is null ? null : Map(counterpart, sourceReviews);
        var caseId = ProductProofDigest.Of(new { target, source });
        List<string> blockers = [];
        List<string> actions = [];
        Guid? renewableLinkId = null;
        if (!enabled) blockers.Add(ProofCaseWire.Disabled);
        if (counterpart is not null && ApplicabilityRules.Suggest(row, counterpart, DateOnly.FromDateTime(asOf.UtcDateTime))?
            .Checks.Any(check => check.Field == CandidateFields.DeclaredOrigin && !check.Equal) == true)
            blockers.Add(ApplicabilityWire.OriginConflict);
        if (kind is ProofCaseWire.Unsupported or ProofCaseWire.Ambiguous)
            blockers.Add(kind == ProofCaseWire.Ambiguous ? ProofCaseWire.BaselineAmbiguous : ProofCaseWire.Unreviewable);
        else if (kind is ProofCaseWire.Missing or ProofCaseWire.Legacy)
        {
            if (targetReviews is not null && IdentityMatches(left, ProductProofRules.WorkbookIdentity(targetReviews)))
                actions.Add(ProofCaseWire.Establish);
            else blockers.Add(ProofCaseWire.IdentityReviewRequired);
            if (kind == ProofCaseWire.Missing) blockers.Add(ProofCaseWire.BaselineRequired);
        }
        else if (proof is not { BaselineActive: true }) blockers.Add(ProofCaseWire.BaselineInactive);
        else
        {
            actions.Add(ProofCaseWire.Rely);
            if (counterpart is null) blockers.Add(ProofCaseWire.SelectedSourceRequired);
            else if (sourceReviews is null || !SourceAllowed(row, counterpart, asOf) || line is null ||
                !ProductProofRules.Links(line.Identity, sourceReviews) || !ProofCaseQualification.Ready(sourceReviews, asOf))
                blockers.Add(ProofCaseWire.ExactSourceUnconfirmed);
            else
            {
                var history = proof.Links.Where(link => link.Source.DocumentId == counterpart.Reference.DocumentId &&
                    link.Location == sourceReviews.Location).ToArray();
                var parents = history.Select(item => item.RenewedFrom).OfType<Guid>().ToHashSet();
                var current = history.Where(item => !parents.Contains(item.Id)).Take(2).ToArray();
                if (history.Length == 0) actions.Add(ProofCaseWire.Link);
                else if (current is [var latest] && !PinsCurrent(latest, sourceReviews))
                {
                    actions.Add(ProofCaseWire.Renew);
                    renewableLinkId = latest.Id;
                    blockers.Add(ProofCaseWire.RenewalRequired);
                }
                else blockers.Add(ProofCaseWire.AlreadyLinked);
            }
        }

        var baseline = new ProofCaseBaseline(kind, line?.Id);
        var expectedDigest = ProductProofDigest.Of(new
        {
            caseId, target = Fence(left), source = right is null ? null : Fence(right), baseline,
            comparisons = proof?.Comparisons.Select(comparison => new
            {
                comparison.Field, comparison.Revision, version = comparison.History.LastOrDefault()?.Version ?? 0
            }),
            links = proof?.Links.Select(link => new { link.Id, link.RenewedFrom, link.Active }),
            blockers = blockers.Where(blocker => blocker != ProofCaseWire.Disabled),
            actions
        });
        return new(caseId, expectedDigest, enabled, left, baseline, blockers, enabled ? actions : [], right, proof, [], false, enabled ? renewableLinkId : null);
    }

    /// <summary>Compare the current reviewed workbook identity to the same printed physical input.</summary>
    internal static bool IdentityMatches(ProofCaseRow row, ProductIdentity? identity) =>
        identity is not null && identity.ProductId == row.ProductKey && identity.LineId == row.LineKey &&
        identity.PartId == row.PartId && identity.LotId == row.LotId && identity.SupplierId == row.SupplierId;

    /// <summary>Use the established lot/revision/party/validity conflict policy, not a caller-selected subset of keys.</summary>
    internal static bool SourceAllowed(ApplicabilityRow row, ApplicabilityRow counterpart, DateTimeOffset asOf) =>
        row.Reference.DocumentId != counterpart.Reference.DocumentId &&
        counterpart.Reference.Kind == ObservationWire.Declaration &&
        ApplicabilityRules.Suggest(row, counterpart, DateOnly.FromDateTime(asOf.UtcDateTime)) is { State: ApplicabilityWire.Candidate };

    /// <summary>Check approved heads for every earlier selected row and separately pinned qualification claim.</summary>
    internal static bool PinsCurrent(ProductLink link, ProductReviewedRow row) =>
        Current(link.Source.Assertions, row.Claims) && Current(link.QualificationAssertions ?? [], row.Metadata) &&
        ProductWorkbookValidity.LinkRestriction(ProductSourceQualifications.Metadata(row), link, row) is null;

    /// <summary>Verify every pin is still present at the identical approved version among claims.</summary>
    private static bool Current(IReadOnlyList<ProductAssertionRef> pins, IReadOnlyList<ProductReviewedClaim> claims)
    {
        var approved = claims.Select(ProductProofRules.Value).OfType<ProductValue>()
            .Select(value => new ProductAssertionRef(value.AssertionId!, value.Version!.Value)).ToHashSet();
        return pins.All(approved.Contains);
    }

    /// <summary>Pair exact attributable values with independently discovered immutable review IDs.</summary>
    private static ProofCaseRow Map(ApplicabilityRow row, ProductReviewedRow? reviews)
    {
        var (reference, _, _) = row;
        var keys = ApplicabilityRules.Identity(row);
        var claims = reviews is null ? [] : reviews.Claims.Select(claim => Claim(claim, ProofCaseWire.RowClaim))
            .Concat(reviews.Metadata.Select(claim => Claim(claim, ProofCaseWire.MetadataClaim))).ToArray();
        return new(reference.DocumentId, reference.ProjectionVersion, reference.RowKey, reference.SourceFingerprint,
            reference.Locator, reference.Kind, keys.Product, keys.Revision, keys.Line, keys.Part, keys.Supplier, keys.Lot, claims);
    }

    /// <summary>Expose the original citation and the separately authorized effective value and unit of claim.</summary>
    private static ProofCaseClaim Claim(ProductReviewedClaim claim, string locationKind)
    {
        var effective = ProductProofRules.Value(claim);
        return new(claim.Source.Target.AssertionId, claim.Head?.Version ?? 0,
            claim.Source.Assertion.Field, claim.Head?.Action, claim.Source.Assertion, locationKind,
            effective?.Value, effective?.Unit);
    }

    /// <summary>Capture row fingerprint and independent assertion review heads, excluding extraneous payload text.</summary>
    private static object Fence(ProofCaseRow row) => new
    {
        row.SourceFingerprint, row.Locator,
        claims = row.Assertions.Select(item => new { item.AssertionId, item.Version, item.ReviewAction })
    };
}
