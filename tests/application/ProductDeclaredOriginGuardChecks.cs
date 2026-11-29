using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using static HackthonSpurs.Application.Tests.ApplicabilityOriginFixtures;
using static HackthonSpurs.Application.Tests.ProductProofPublications;

namespace HackthonSpurs.Application.Tests;

/// <summary>Drive real legacy commands and tracker against physically conflicting synthetic published origins.</summary>
internal sealed class ProductDeclaredOriginGuardChecks
{
    private readonly Guid bom = Guid.NewGuid();
    private readonly Guid certificate = Guid.NewGuid();
    private readonly ProductProofPublications publications = new();
    private readonly ProductProofTestLedger ledger = new();
    private readonly TimeProvider clock = TimeProvider.System;
    private readonly ProductLineQueries proof;
    private readonly PrivateValueTrackerQueries tracker;
    private readonly ReviewSources sources;
    private readonly ProductReviewRows rows;

    /// <summary>Initialize the actual command and query handlers against the synthetic transcript and ledger.</summary>
    private ProductDeclaredOriginGuardChecks()
    {
        ledger.ReceiptHashes.Add(bom, bom.ToString());
        ledger.ReceiptHashes.Add(certificate, certificate.ToString());
        sources = new(new ExtractEvidenceCandidates(publications));
        rows = new(sources, publications);
        proof = new(ledger, rows, clock);
        tracker = new(new NativeBomProjection(publications), ledger, proof, clock, TrackerObservationFixture.None);
    }

    /// <summary>Test current reliance, correction, rejection and the separate agreement and no-origin controls.</summary>
    internal static async Task RunAsync()
    {
        await new ProductDeclaredOriginGuardChecks().ConflictAsync(false);
        await new ProductDeclaredOriginGuardChecks().ConflictAsync(true);
        await new ProductDeclaredOriginGuardChecks().GenerationAsync();
        await new ProductDeclaredOriginGuardChecks().NewCaseAsync();
        await new ProductDeclaredOriginGuardChecks().NonconflictAsync("China");
        await new ProductDeclaredOriginGuardChecks().NonconflictAsync(null);
    }

    /// <summary>Access real legacy create and link handlers, setting the independently selected BOM and source reviews.</summary>
    private async Task<ProductLineDetail> LinkAsync(string? printed, bool reviewed)
    {
        var baseline = await publications.ApproveAsync(bom, Bom(bom, printed), reviewed ? null : CandidateFields.DeclaredOrigin);
        var external = await publications.ApproveAsync(certificate, Declaration(certificate));
        var created = await new CreateProductLine(rows, ledger, clock).ExecuteAsync(new(Guid.NewGuid(),
            "Exact synthetic workbook baseline.", null, null, baseline), Actor, default);
        var line = created.Value ?? throw new InvalidOperationException("Synthetic BOM not admitted: " + created.Error);
        await CoverageAsync(null);
        var linked = await new LinkProductSource(ledger, rows, proof, ledger, clock).ExecuteAsync(line.Id,
            new(Guid.NewGuid(), "Associate the exact synthetic independent row.", external), Actor, default);
        return linked.Value ?? throw new InvalidOperationException("Expected a saved association, not proof: " + linked.Error);
    }

    /// <summary>Prove an unreviewed or separately approved contradictory raw origin cannot receive a country from a link alone.</summary>
    private async Task ConflictAsync(bool initiallyReviewed)
    {
        var linked = await LinkAsync("Canada", initiallyReviewed);
        var url = linked.Line.Id;
        var compare = Declared(linked);
        var source = compare.Sources.Single();
        var baseline = await OriginIdAsync(bom);
        await CoverageAsync(null, initiallyReviewed ? TrackerWire.OriginConflict : TrackerWire.OriginBomReviewRequired);
        Check.Require(compare.History.Count == 0 && compare.Decision is null && source.EligibleForReliance == initiallyReviewed,
            "An unreconciled link has no decision; a new choice needs the exact BOM origin review.");
        if (!initiallyReviewed)
        {
            var premature = await RelyAsync(url, compare, source.AssertionId);
            Check.Require(premature.Error == Errors.ProductRelianceUnavailable,
                "A current digest cannot make a premature documentary choice eligible.");
            publications.Review(bom, baseline, ReviewLexicon.Accept);
            var afterReview = Declared((await proof.DetailAsync(url, default)).Value!);
            Check.Require(afterReview.Revision != compare.Revision, "Review binds the new exact BOM head to the comparison.");
            Check.Require((await RelyAsync(url, compare, source.AssertionId)).Error == Errors.ProductVersionConflict,
                "A decision prepared before BOM review cannot authorize the current pair.");
            compare = afterReview;
            await CoverageAsync(null, TrackerWire.OriginConflict);
        }

        Check.Require((await RelyAsync(url, compare, source.AssertionId)).Value is { Version: 1 },
            "A separate current documentary decision over both cited heads is allowed.");
        await CoverageAsync("CN");
        publications.Review(bom, baseline, ReviewLexicon.Correct, "CN");
        compare = Declared((await proof.DetailAsync(url, default)).Value!);
        Check.Require(compare.History is [{ Version: 1 }] && compare.Decision is null,
            "Correcting the printed BOM token to agree does not preserve authorization or erase the historical choice.");
        await CoverageAsync(null, TrackerWire.OriginConflict);
        publications.Review(bom, baseline, ReviewLexicon.Reject);
        await CoverageAsync(null, TrackerWire.OriginBomReviewRequired);
        publications.Review(bom, baseline, ReviewLexicon.Accept);
        await CoverageAsync(null, TrackerWire.OriginConflict);
        publications.Review(certificate, source.AssertionId, ReviewLexicon.Reject);
        await CoverageAsync(null);
        publications.Review(certificate, source.AssertionId, ReviewLexicon.Accept);
        await CoverageAsync(null, ApplicabilityWire.SourceVersionChanged);
    }

    /// <summary>Unpin the exact current generations even when every extracted value, coordinate and review is logically identical.</summary>
    private async Task GenerationAsync()
    {
        var linked = await LinkAsync("Canada", true);
        var compare = Declared(linked);
        var selected = compare.Sources.Single();
        var reliance = await RelyAsync(linked.Line.Id, compare, selected.AssertionId);
        Check.Require(reliance.Value is { Version: 1 }, "First decision uses both exact current publications.");
        await CoverageAsync("CN");
        foreach (Guid receipt in new[] { bom, certificate })
        {
            publications.Publications[receipt] += " ";
            var latest = Declared((await proof.DetailAsync(linked.Line.Id, default)).Value!);
            var current = latest.Sources.Single();
            Check.Require(latest.Baseline?.AssertionId == compare.Baseline?.AssertionId && latest.Baseline?.Version == compare.Baseline?.Version &&
                current.AssertionId == selected.AssertionId && current.Version == selected.Version &&
                latest.Revision != compare.Revision && latest.Decision is null,
                "A different stored generation must unpin reliance even when both logical claims and their review versions stay identical.");
            Check.Require(latest.History.Count == compare.History.Count + 1 &&
                (await RelyAsync(linked.Line.Id, compare with { History = latest.History }, selected.AssertionId)).Error == Errors.ProductVersionConflict,
                "An exact previous event remains historical and an old digest cannot authorize the replacement generation.");
            await CoverageAsync(null, TrackerWire.OriginConflict);
            Check.Require((await RelyAsync(linked.Line.Id, latest, selected.AssertionId)).Value is not null,
                "A new separate reliance can address the exact currently cited pair.");
            compare = latest;
            await CoverageAsync("CN");
        }
    }

    /// <summary>Expose both exact review paths, without offering a new link or renewal over contradictory originals.</summary>
    private async Task NewCaseAsync()
    {
        var baseline = await publications.ApproveAsync(bom, Bom(bom), CandidateFields.DeclaredOrigin);
        await publications.ApproveAsync(certificate, Declaration(certificate));
        var created = await new CreateProductLine(rows, ledger, clock).ExecuteAsync(new(Guid.NewGuid(),
            "Establish exact invented BOM without linking a source.", null, null, baseline), Actor, default);
        var fixtures = new ApplicabilityOriginFixtures();
        var material = fixtures.Store(bom, publications.Publications[bom], 4);
        var declaration = fixtures.Store(certificate, publications.Publications[certificate], 2);
        var target = material.Reference;
        ledger.ScopeForReadFixture(created.Value!, new(Guid.NewGuid(), bom, target.ProjectionVersion, Product,
            Product, Revision, target.SourceFingerprint, target.RowKey, target.Locator, true));
        var query = new ProofCaseQueries(fixtures, publications, ledger, rows, new NativeBomProjection(publications),
            proof, ledger, new(true), clock);
        var caseView = (await query.ExecuteAsync(Selector(material), Selector(declaration), default)).Value!;
        Check.Require(caseView.WritesEnabled && caseView.Baseline.Kind == ProofCaseWire.Scoped &&
            caseView.Proof?.Comparisons.All(item => item.Sources.Count == 0) == true &&
            caseView.Blockers.Contains(ApplicabilityWire.OriginConflict) &&
            !caseView.AvailableActions.Contains(ProofCaseWire.Link) && !caseView.AvailableActions.Contains(ProofCaseWire.Renew) &&
            caseView.Target.Assertions.Any(item => item.Field == CandidateFields.DeclaredOrigin && item.Version == 0) &&
            caseView.Source?.Assertions.Any(item => item.Field == CandidateFields.DeclaredOrigin && item.Version == 1) == true,
            "Original comparison restricts a new association but exposes exact reviewable sources and versions on either side.");
    }

    /// <summary>Preserve the physical source selector from one published observation.</summary>
    private static ProofCaseSelector Selector(ApplicabilityRow row) =>
        new(row.Reference.DocumentId, row.Reference.ProjectionVersion, row.Reference.RowKey);

    /// <summary>Leave agreeing or absent BOM country coverage and its original digest unchanged by an unrelated generation.</summary>
    private async Task NonconflictAsync(string? printed)
    {
        var linked = await LinkAsync(printed, false);
        Check.Require(Declared(linked).Decision is null, "The independent agreeing or unconstrained link needs no conflict override.");
        await CoverageAsync("CN");
        publications.Publications[bom] += " ";
        publications.Publications[certificate] += " ";
        var detail = (await proof.DetailAsync(linked.Line.Id, default)).Value!;
        Check.Require(Declared(linked).Revision == Declared(detail).Revision,
            "Unconflicted legacy digest must remain compatible across logically identical readings.");
        await CoverageAsync("CN");
    }

    /// <summary>Retrieve the actual declared-country review identity from the compiled projection for a receipt.</summary>
    private async Task<string> OriginIdAsync(Guid receipt)
    {
        var view = await new CandidateReviewQueries(sources, publications).ListAsync(receipt, 0, 50, default);
        return view.Value!.Items.Single(item => item.Source.Field == CandidateFields.DeclaredOrigin).AssertionId;
    }

    /// <summary>Use the named exact comparison and current history version to attempt one separate documentary reliance.</summary>
    private Task<ReviewResult<ProductRelianceDecision>> RelyAsync(Guid line, ProductComparison compare, string claim) =>
        new SaveProductReliance(ledger, proof, ledger, clock).ExecuteAsync(line, new(Guid.NewGuid(), compare.Field,
            compare.Revision, compare.History.LastOrDefault()?.Version ?? 0, ProductWire.RelyOnSource,
            "Explicitly prefer this separately reviewed synthetic declaration.", claim), Actor, default);

    /// <summary>Verify documentary coverage and original cost remain independent for this selected BOM.</summary>
    private async Task CoverageAsync(string? country, string? reason = null)
    {
        var view = (await tracker.ReadAsync(new(Product, Revision, bom, null), default)).Value!;
        var line = view.Lines.Single();
        Check.Require(view.TotalValue == 25m && view.EvidenceCoveragePercent == (country is null ? 0m : 100m) &&
            line.OriginCountry == country && (reason is null || line.OriginIssue == reason),
            $"25 CAD basis; expected country={country ?? "unknown"}, reason={reason ?? "any"}; " +
            $"actual country={line.OriginCountry ?? "unknown"}, coverage={view.EvidenceCoveragePercent}, issue={line.OriginIssue}.");
    }

    /// <summary>Select the declared-country comparison on an exact product detail.</summary>
    private static ProductComparison Declared(ProductLineDetail detail) =>
        detail.Comparisons.Single(item => item.Field == CandidateFields.DeclaredOrigin);
}
