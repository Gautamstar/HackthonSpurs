using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using static HackthonSpurs.Application.Tests.ProductProofPublications;

namespace HackthonSpurs.Application.Tests;

/// <summary>Exercise certificate qualification and immutable reliance through the real Application entry points.</summary>
internal sealed class ProductCertificateChecks
{
    private const string Title = "Document type: Origin Certificate";
    private const string Period = "Valid from: 2031-01-02\nValid to: 2031-01-03";
    private const string Row = "Product | Line | Part | HS code | Country of Origin\nCERT-P | CERT-L | CERT-X | 8479.90 | Canada";
    private readonly ProductProofPublications originals = new();
    private readonly ProductProofTestLedger ledger = new();
    private readonly ProofClock clock = new();
    private readonly ProductLineQueries query;
    private readonly LinkProductSource link;
    private readonly SaveProductReliance rely;
    private readonly CreateProductLine create;

    /// <summary>Compose private use cases with an isolated synthetic ledger and controlled clock.</summary>
    private ProductCertificateChecks()
    {
        var rows = new ProductReviewRows(new ReviewSources(new ExtractEvidenceCandidates(originals)), originals);
        query = new(ledger, rows, clock);
        link = new(ledger, rows, query, ledger, clock);
        rely = new(ledger, query, ledger, clock);
        create = new(rows, ledger, clock);
    }

    /// <summary>Run independent boundary, scope, review and comparison scenarios.</summary>
    internal static async Task RunAsync()
    {
        await new ProductCertificateChecks().VigencyAndHistoryAsync();
        await new ProductCertificateChecks().PartialCertificatesAsync();
        await new ProductCertificateChecks().ScopeAsync();
        await ProductCertificateAliasChecks.RunAsync();
    }

    /// <summary>Require both reviewed endpoints, keep inclusive UTC bounds, and reopen reliance after review or expiry.</summary>
    private async Task VigencyAndHistoryAsync()
    {
        var id = await CreateAsync();
        clock.Now = new(2031, 1, 1, 23, 59, 59, TimeSpan.Zero);
        var (receipt, linked) = await LinkAsync(id, [$"{Title}\n{Period}\n{Row}"]);
        await BlockedAsync(linked, "source_not_current");
        clock.Now = clock.Now.AddSeconds(1);
        linked = (await query.DetailAsync(id, default)).Value!;
        var current = linked.Links.Single();
        Check.Require(current is { ValidFrom: "2031-01-02", ValidTo: "2031-01-03", Certificate.EligibleForReliance: true } &&
            current.Certificate.ReviewedProofs.Select(proof => proof.Field).Order().SequenceEqual(["documentType", "validFrom", "validTo"]) &&
            current.Certificate.ReviewedProofs.All(proof => proof is { Version: 1, Source: { } } &&
                proof.Source.Evidence.All(evidence => evidence.Locator.Page == 1)),
            "Opening the interval at UTC midnight must use the exact approved and located type and endpoints.");
        var declared = Find(linked, CandidateFields.DeclaredOrigin);
        Check.Require(declared.Sources.Single().EligibleForReliance &&
            (await rely.ExecuteAsync(id, Input(linked, field: declared.Field), Actor, default)).Value is not null,
            "An explicitly located origin can qualify after full linkage, not because the certificate invents a country.");

        var stale = Input(linked);
        var saved = (await rely.ExecuteAsync(id, stale, Actor, default)).Value!;
        var start = await MetadataAsync(receipt, CandidateFields.ValidFrom);
        originals.Review(receipt, start, "accept");
        linked = (await query.DetailAsync(id, default)).Value!;
        var reviewed = Find(linked);
        Check.Require(reviewed.Decision is null && reviewed.History.Single() == saved &&
            saved.ComparedSources.Single().Certificate!.ReviewedProofs.Single(proof => proof.Field == "validFrom").Version == 1 &&
            linked.Links.Single().Certificate!.ReviewedProofs.Single(proof => proof.Field == "validFrom").Version == 2 &&
            (await rely.ExecuteAsync(id, stale with { OperationId = Guid.NewGuid() }, Actor, default)).Error == Errors.ProductVersionConflict,
            "Even accepting the same date again must invalidate the former comparison and retain the original versioned evidence.");

        clock.Now = new(2031, 1, 3, 23, 59, 59, TimeSpan.Zero);
        linked = (await query.DetailAsync(id, default)).Value!;
        var lastDay = (await rely.ExecuteAsync(id, Input(linked), Actor, default)).Value!;
        Check.Require(lastDay.Version == 2 && lastDay.ComparedSources.Single().EligibleForReliance,
            "The closing UTC date must remain eligible through the end of that day.");
        clock.Now = clock.Now.AddSeconds(1);
        linked = (await query.DetailAsync(id, default)).Value!;
        await BlockedAsync(linked, "source_expired");
        await BlockedAsync(linked, "source_expired", CandidateFields.DeclaredOrigin);
        Check.Require(Find(linked).Decision is null && Find(linked).History.Last() == lastDay,
            "Expiry changes the active comparison without rewriting the formerly valid reliance.");

        clock.Now = Instant;
        var type = await MetadataAsync(receipt, CandidateFields.DocumentType);
        originals.Review(receipt, type, "correct", "supplier_invoice");
        linked = (await query.DetailAsync(id, default)).Value!;
        Check.Require(linked.Links.Single().DocumentType == "supplier_invoice",
            "Retain the visible authorized correction separately from the original certificate classification.");
        await BlockedAsync(linked, "origin_type_unconfirmed");
        originals.Review(receipt, type, "reject");
        await BlockedAsync((await query.DetailAsync(id, default)).Value!, "origin_type_unconfirmed");
        originals.Review(receipt, type, "accept");
        originals.Review(receipt, start, "unresolved");
        await BlockedAsync((await query.DetailAsync(id, default)).Value!, "origin_validity_unconfirmed");
        originals.Review(receipt, start, "correct", "2031-01-04");
        await BlockedAsync((await query.DetailAsync(id, default)).Value!, "metadata_conflict");
    }

    /// <summary>Check that partial evidence and unreviewed types cannot rely, without gating independent invoice HS.</summary>
    private async Task PartialCertificatesAsync()
    {
        var id = await CreateAsync();
        var (_, issueOnly) = await LinkAsync(id, [$"{Title}\nIssue date: 2031-01-01\nValid to: 2031-12-31\n{Row}"]);
        await BlockedAsync(issueOnly, "origin_validity_unconfirmed");
        await BlockedAsync(issueOnly, "origin_validity_unconfirmed", CandidateFields.DeclaredOrigin);
        var (_, pending) = await LinkAsync(id, [$"{Title}\n{Period}\n{Row}"], unreviewed: "documentType");
        Check.Require(Find(pending).Sources.Any(source => source.Certificate is { EligibleForReliance: false }),
            "The original candidate gates a receipt from its first projection, before type review.");
        await BlockedAsync(pending, "origin_type_unconfirmed");
        var (invoice, withInvoice) = await LinkAsync(id, [$"Document type: Supplier Invoice\n{Row}"]);
        Check.Require(withInvoice.Links.Single(item => item.Source.DocumentId == invoice).Certificate is null &&
            Find(withInvoice).Sources.Single(item => item.DocumentId == invoice).EligibleForReliance,
            "An independent supplier invoice is not a certificate and its HS is not subjected to the certificate policy.");
        originals.Review(invoice, await MetadataAsync(invoice, CandidateFields.DocumentType), "correct", "origin_certificate");
        var changed = (await query.DetailAsync(id, default)).Value!;
        Check.Require(changed.Links.Single(item => item.Source.DocumentId == invoice).Certificate is
            { EligibleForReliance: false, Restriction: "origin_validity_unconfirmed" } &&
            !Find(changed).Sources.Single(item => item.DocumentId == invoice).EligibleForReliance,
            "An explicit correction to certificate type must not permit an undated receipt to bypass the certificate rule.");
    }

    /// <summary>Ensure the reviewed date range remains in its original scope and classification-only links never supply origin.</summary>
    private async Task ScopeAsync()
    {
        var id = await CreateAsync();
        var (_, misplaced) = await LinkAsync(id, [$"{Title}\n{Row}", Period]);
        await BlockedAsync(misplaced, "origin_validity_unconfirmed");
        var (_, ambiguous) = await LinkAsync(id, [$"{Title}\n{Period}\n{Row}\n\nPart | HS code\nOTHER-1 | 7326.90"], rowLine: 5);
        await BlockedAsync(ambiguous, "source_scope_conflict");
        Check.Require(ambiguous.Links.Single(item => item.Certificate?.Restriction == "source_scope_conflict")
            .Certificate!.ReviewedProofs.Count == 0, "An ambiguous certificate cannot lend its examined dates to a table.");
        var (_, linked) = await LinkAsync(id, [$"{Title}\n{Period}\nPart | HS code | Manufacturing Origin\nCERT-X | 8479.90 | Mexico"],
            hsOnly: true);
        var limited = linked.Links.Single(item => item.UniquePartHsOnly);
        Check.Require(limited.Certificate is { EligibleForReliance: true } &&
            Find(linked).Sources.Single(item => item.LinkId == limited.Id).EligibleForReliance &&
            linked.Comparisons.Where(item => item.Field != CandidateFields.SuggestedHs)
                .All(item => item.Sources.All(source => source.LinkId != limited.Id)),
            "A qualified certificate on the classification-only link can support its HS, never manufacturing or declared origin.");
        var part = await MetadataAsync(limited.Source.DocumentId, CandidateFields.PartId);
        originals.Review(limited.Source.DocumentId, part, "reject");
        linked = (await query.DetailAsync(id, default)).Value!;
        Check.Require(linked.Links.Single(item => item.Id == limited.Id) is
            { Active: false, Certificate: { EligibleForReliance: false } },
            "A no-longer-active row cannot show an eligible certificate.");
    }

    /// <summary>Create the synthetic reference line used by linked receipt assertions.</summary>
    private async Task<Guid> CreateAsync() =>
        (await create.ExecuteAsync(new(Guid.NewGuid(), "Invented control.", new("CERT-P", "CERT-L", "CERT-X"), [], null),
            Actor, default)).Value!.Id;

    /// <summary>Publish independent invented pages and link their reviewed row with an optional classification-only scope.</summary>
    private async Task<(Guid Receipt, ProductLineDetail Detail)> LinkAsync(Guid line, string[] pages,
        bool hsOnly = false, string? unreviewed = null, int? rowLine = null)
    {
        var receipt = Guid.NewGuid();
        ledger.ReceiptHashes[receipt] = receipt.ToString();
        var source = await originals.ApproveAsync(receipt, CandidateChecks.OcrResult(receipt, pages), unreviewed, rowLine);
        var result = await link.ExecuteAsync(line, new(Guid.NewGuid(), "Invented source checked.", source, hsOnly), Actor, default);
        Check.Require(result.Value is not null, "The synthetic row must link: " + result.Error);
        return (receipt, result.Value!);
    }

    /// <summary>Find the review identity for the specified candidate field on the first physical page of receipt.</summary>
    private async Task<string> MetadataAsync(Guid receipt, string field)
    {
        var reviews = new CandidateReviewQueries(new ReviewSources(new ExtractEvidenceCandidates(originals)), originals);
        return (await reviews.ListAsync(receipt, 0, 50, default)).Value!.Items
            .Single(item => item.Source.Field == field && item.Source.Evidence[0].Locator.Page == 1).AssertionId;
    }

    /// <summary>Assert that a fresh reliance request on the specified blocked certificate is refused by the write command.</summary>
    private async Task BlockedAsync(ProductLineDetail detail, string restriction, string field = CandidateFields.SuggestedHs)
    {
        var source = Find(detail, field).Sources.Single(item => item.Certificate?.Restriction == restriction);
        Check.Require(!source.EligibleForReliance && source.Restriction == restriction &&
            detail.Links.Single(item => item.Id == source.LinkId).Certificate is { EligibleForReliance: false } &&
            (await rely.ExecuteAsync(detail.Line.Id, Input(detail, source, field), Actor, default)).Error == Errors.ProductRelianceUnavailable,
            "A current-revision reliance request must reject the certificate with " + restriction);
    }

    /// <summary>Find a field comparison in the synthetic detail; default to HS.</summary>
    private static ProductComparison Find(ProductLineDetail detail, string field = CandidateFields.SuggestedHs) =>
        detail.Comparisons.Single(item => item.Field == field);

    /// <summary>Build a fresh operation for the current comparison of field and selected source.</summary>
    private static ProductRelianceInput Input(ProductLineDetail detail, ProductComparisonSource? source = null,
        string field = CandidateFields.SuggestedHs)
    {
        var current = Find(detail, field);
        return new(Guid.NewGuid(), current.Field, current.Revision, current.History.LastOrDefault()?.Version ?? 0,
            "rely_on_source", "Invented evidence reviewed.", (source ?? current.Sources.Single()).AssertionId);
    }

    /// <summary>Control the certificate evaluation date independently from the environment.</summary>
    private sealed class ProofClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = Instant;

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
