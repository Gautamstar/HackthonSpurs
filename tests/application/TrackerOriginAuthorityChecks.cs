using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using static HackthonSpurs.Application.Tests.ProductProofPublications;

namespace HackthonSpurs.Application.Tests;

/// <summary>Keep later accepted claims and header qualifications outside an already recorded tracker authorization.</summary>
internal sealed class TrackerOriginAuthorityChecks
{
    private const string Product = "TRACK-P";
    private const string Certificate = "Document type: Origin Certificate\nValid from: 2031-01-02\nValid to: 2031-01-03\n" +
        "Product | Line | Part | Country of Origin\nTRACK-P | 10 | PIN-X | Mexico";
    private readonly ProductProofPublications originals = new();
    private readonly ProductProofTestLedger ledger = new();
    private readonly ReviewSources reviewSources;
    private readonly ProductLineQueries products;
    private readonly PrivateValueTrackerQueries tracker;
    private readonly CreateProductLine create;
    private readonly LinkProductSource link;
    private readonly SaveProductReliance rely;

    /// <summary>Compose real use cases over isolated synthetic publication, review and product stores.</summary>
    private TrackerOriginAuthorityChecks()
    {
        var clock = new ProofClock();
        reviewSources = new(new ExtractEvidenceCandidates(originals));
        var rows = new ProductReviewRows(reviewSources, originals);
        products = new(ledger, rows, clock);
        tracker = new(new NativeBomProjection(originals), ledger, products, clock, TrackerObservationFixture.None);
        create = new(rows, ledger, clock);
        link = new(ledger, rows, products, ledger, clock);
        rely = new(ledger, products, ledger, clock);
    }

    /// <summary>Challenge new origin claims and ancillary header reviews immediately after an existing association.</summary>
    internal static async Task RunAsync()
    {
        await new TrackerOriginAuthorityChecks().LaterApprovalAsync(CandidateFields.DeclaredOrigin, Instant.AddSeconds(1));
        await new TrackerOriginAuthorityChecks().LaterApprovalAsync(CandidateFields.ValidTo, Instant.AddSeconds(1));
        await new TrackerOriginAuthorityChecks().LaterApprovalAsync(CandidateFields.ValidTo, Instant);
    }

    /// <summary>Accept one originally omitted field after linking the row, even when decidedAt ties the link; comparison may change, authorization may not.</summary>
    private async Task LaterApprovalAsync(string omitted, DateTimeOffset decidedAt)
    {
        Guid bom = Guid.NewGuid(), cert = Guid.NewGuid();
        ledger.ReceiptHashes[bom] = bom.ToString();
        ledger.ReceiptHashes[cert] = cert.ToString();
        var baseline = await originals.ApproveAsync(bom, TrackerOriginChecks.Bom(bom, "A"));
        var target = (await create.ExecuteAsync(new(Guid.NewGuid(), "Authority fixture.", null, null, baseline), Actor, default)).Value!;
        var submitted = await originals.ApproveAsync(cert, CandidateChecks.OcrResult(cert, [Certificate]), unreviewed: omitted);
        var linked = await link.ExecuteAsync(target.Id, new(Guid.NewGuid(), "The earlier selected values only.", submitted), Actor, default);
        Check.Require(linked.Value?.Links is [{ Active: true }], "Synthetic relationship should exist without granting documentary proof.");
        var selected = new TrackerSelection(Product, "A", bom, null);
        Check.Require((await tracker.ReadAsync(selected, default)).Value is { EvidenceCoveragePercent: 0m },
            "The initially unqualified receipt cannot add coverage.");

        var claims = await new CandidateReviewQueries(reviewSources, originals).ListAsync(cert, 0, 50, default);
        var later = claims.Value!.Items.Single(item => item.Source.Field == omitted);
        originals.Review(cert, later.AssertionId, "accept", decidedAt: decidedAt);
        var detail = (await products.DetailAsync(target.Id, default)).Value!;
        var comparison = detail.Comparisons.Single(item => item.Field == CandidateFields.DeclaredOrigin);
        var origin = comparison.Sources.Single();
        Check.Require(origin.EligibleForReliance &&
            detail.TrackerOriginAuthorizations.Single() is { Eligible: false } authority &&
            authority.LinkId == origin.LinkId && authority.AssertionId == origin.AssertionId && authority.Version == origin.Version,
            "A comparison may be eligible for a new product decision while that exact value cannot count under the existing tracker link.");
        var decision = await rely.ExecuteAsync(target.Id, new(Guid.NewGuid(), comparison.Field, comparison.Revision,
            0, ProductWire.RelyOnSource, "Synthetic product-only decision.", origin.AssertionId), Actor, default);
        Check.Require(decision.Value is not null &&
            (await tracker.ReadAsync(selected, default)).Value is { EvidenceCoveragePercent: 0m } stillUnknown &&
            stillUnknown.Lines.Single().OriginProofs.Count == 0,
            "An ordinary explicit product decision must not silently renew the original tracker authorization.");

        var complete = omitted == CandidateFields.DeclaredOrigin ? submitted with
            { Assertions = submitted.Assertions.Append(new(later.AssertionId, 1)).ToArray() } : submitted;
        var duplicate = await link.ExecuteAsync(target.Id, new(Guid.NewGuid(), "Attempt to replace pins in place.", complete), Actor, default);
        Check.Require(duplicate.Error == Errors.ProductLinkConflict,
            "The old receipt association is immutable; a new operation on the same source is not a renewal command.");
    }

    /// <summary>Provide a deterministic requested instant after the fixture's initial and later approvals.</summary>
    private sealed class ProofClock : TimeProvider
    {
        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Instant;
    }
}
