using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Commands;

/// <summary>Link a currently qualified exact reviewed source or explicitly append a replacement authorization for a stale link.</summary>
public sealed class ProofCaseSourceActions(IProductLineReads reads, IProductLineWriter product, IProofCaseWriter writer)
{
    /// <summary>Revalidate source pins, expiry, identity, genealogy and original hash before appending the intended event.</summary>
    internal async Task<ReviewResult<ProofCaseEvent>> ExecuteAsync(ProofCaseState state, ProofCaseActionInput input,
        Guid actor, DateTimeOffset asOf, string fingerprint, CancellationToken ct)
    {
        if (state.Line is not { Scope: not null, Source: { } baselineRef } line ||
            state.View.Proof is not { BaselineActive: true } proof || state.TargetReviews is not { } baseline ||
            state.Source is not { } observed || state.SourceReviews is not { } current ||
            !ProofCasePresentation.SourceAllowed(state.Target, observed, asOf))
            return new(Error: Errors.ProofCaseUnavailable);
        if (!baselineRef.Assertions.All(References(baseline.Claims).Contains)) return new(Error: Errors.ProductVersionConflict);

        var requested = input.Assertions!.ToHashSet();
        var selected = current with { Claims = Pinned(current.Claims, requested), Metadata = Pinned(current.Metadata, requested) };
        var pins = References(selected.Claims);
        var qualifications = References(selected.Metadata);
        var refOnRow = new ProductSourceRef(observed.Reference.DocumentId, pins);
        if (pins.Length + qualifications.Length != requested.Count ||
            !ApplicabilityProvenance.Matches(observed, current.Location, selected.Claims.Where(c => c.Head is not null)
                .Select(c => c.Source.Assertion).ToArray()) ||
            !ProductProofRules.Links(line.Identity, current) ||
            !ProductProofRules.CoversIdentity(line.Identity, current, refOnRow, workbook: false) ||
            !ProofCaseQualification.Allows(current, selected, asOf))
            return new(Error: Errors.ProductSourceUnconfirmed);

        var saved = proof.Links;
        if (saved.Count >= Policy.MaxProductLinks) return new(Error: Errors.ProductLinkLimit);
        var hash = await reads.ReceiptHashAsync(refOnRow.DocumentId, ct);
        if (hash is null) return new(Error: Errors.DocumentNotFound);
        if (hash == await reads.ReceiptHashAsync(baselineRef.DocumentId, ct)) return new(Error: Errors.ProductLinkConflict);

        var link = new ProductLink(Guid.NewGuid(), input.OperationId, input.Reason, actor, asOf,
            refOnRow, Location: current.Location, RenewedFrom: input.LinkId, QualificationAssertions: qualifications);
        bool inserted;
        if (input.Action == ProofCaseWire.Renew)
        {
            var parent = saved.SingleOrDefault(item => item.Id == input.LinkId);
            if (parent is null || parent.Source.DocumentId != refOnRow.DocumentId || parent.Location != current.Location ||
                parent.UniquePartHsOnly || parent.ReviewedBlanketSupplier || saved.Any(item => item.RenewedFrom == parent.Id) ||
                ProofCasePresentation.PinsCurrent(parent, current))
                return new(Error: Errors.ProofCaseUnavailable);
            inserted = await writer.AppendRenewalAsync(line.Id, link, parent.Id, fingerprint, ct);
        }
        else
        {
            if (saved.Any(item => item.Source.DocumentId == refOnRow.DocumentId && item.Location == current.Location))
                return new(Error: Errors.ProductLinkConflict);
            inserted = await product.InsertLinkAsync(line.Id, link, hash, ProductProofDigest.Of(current.Location), fingerprint, ct);
        }
        return inserted ? new(new(input.Action, input.OperationId, link.Id, line.Id)) : new(Error: Errors.ProductLinkConflict);
    }

    /// <summary>Retain the original observations but remove human authority for refs not explicitly selected.</summary>
    private static ProductReviewedClaim[] Pinned(IReadOnlyList<ProductReviewedClaim> claims, HashSet<ProductAssertionRef> refs) =>
        claims.Select(claim => claim.Head is { } head &&
            refs.Contains(new(claim.Source.Target.AssertionId, head.Version)) ? claim : claim with { Head = null }).ToArray();

    /// <summary>Read only exact currently approved normalized version refs from claims.</summary>
    private static ProductAssertionRef[] References(IReadOnlyList<ProductReviewedClaim> claims) =>
        claims.Select(ProductProofRules.Value).OfType<ProductValue>()
            .Select(value => new ProductAssertionRef(value.AssertionId!, value.Version!.Value)).ToArray();
}
