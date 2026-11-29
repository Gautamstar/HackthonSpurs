using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using static HackthonSpurs.Application.Tests.ProductProofPublications;

namespace HackthonSpurs.Application.Tests;

/// <summary>Exercise equivalent certificate headings and labelled types through the private reliance command.</summary>
internal static class ProductCertificateAliasChecks
{
    private const string Issuer = "Invented Issuing Authority";
    private const string Period = "Valid from: 2031-01-02\nValid to: 2031-01-03";
    private const string Row = "Product | Line | Part | HS code\nALIAS-P | ALIAS-L | ALIAS-X | 8479.90";

    /// <summary>Check supported English and French forms, controls for look-alike prose, and receipt-page boundaries.</summary>
    internal static async Task RunAsync()
    {
        foreach (var alias in new[] { "Origin Certificate", "Certificate of Origin", "Certification of Origin",
            "Certificat d'origine", "Certificat d’origine", "Certification d'origine", "Certification d’origine" })
        {
            await VerifyAliasAsync(alias);
            await VerifyAliasAsync($"Document type: {alias}");
        }
        await VerifyAliasAsync("Type de document : Certification\u00a0d’origine");
        await VerifyAliasAsync("Origin Certificate — REF-1 — 2031-01-02");
        await VerifyAliasAsync("Document type: Origin Certificate — REF-1 — 2031-01-02");
        await VerifyAliasAsync("Origin Certificate", separatePage: true);
        await VerifyDraftAsync("Document type: Draft Certification of Origin");
        await VerifyDraftAsync("Draft Certification of Origin");
        await VerifyDraftAsync("Origin Certificate (Draft)");
        await VerifyDraftAsync("Document type: Origin Certificate (Draft)");
        await VerifyDraftAsync("Document type: Origin Certificate (Draft) — REF-1 — 2031-01-02");
        await VerifyDraftAsync("Origin Certificate — REF-1 — 2031-01-02 (Draft)");
        await VerifyDraftAsync("Type de document : Projet de certificat d’origine");
        await VerifyDraftAsync("Certification d’origine (Brouillon)");
        await VerifyDraftScopeAsync();

        foreach (var lookalike in new[] { "Origin Certificate Instructions", "Document type: Packing List",
            "Instructions for reviewing a draft certification of origin", "Document type: Supplier Invoice" })
        {
            var (source, decision) = await AttemptAsync([$"{Issuer}\n{lookalike}\n{Row}"]);
            Check.Require(source is { Certificate: null, EligibleForReliance: true } && decision.Value?.Version == 1,
                $"A non-certificate must still authorize its reviewed HS: {lookalike}.");
        }
    }

    /// <summary>Require both reviewed dates after an alias and only use dates placed in its own table preamble.</summary>
    private static async Task VerifyAliasAsync(string title, bool separatePage = false)
    {
        var page = $"{Issuer}\n{title}\n{Row}";
        var (blocked, rejection) = await AttemptAsync(separatePage ? [page, Period] : [page]);
        Check.Require(rejection.Error == Errors.ProductRelianceUnavailable && blocked is
            { EligibleForReliance: false, Certificate: { Restriction: "origin_validity_unconfirmed" } } &&
            blocked.Certificate.ReviewedProofs.Single().Source?.Evidence.Single() is { Locator.Page: 1 } citation &&
            citation.Excerpt == title, $"The reviewed type must not authorize undated HS reliance: {title}.");

        var (qualified, saved) = await AttemptAsync([$"{Issuer}\n{title}\n{Period}\n{Row}"]);
        Check.Require(saved.Value is { Version: 1 } recorded && recorded.AssertionId == qualified.AssertionId &&
            recorded.ComparedSources.Single().Certificate is { EligibleForReliance: true } proof &&
            proof.ReviewedProofs.Select(item => item.Field).Order().SequenceEqual(["documentType", "validFrom", "validTo"]) &&
            proof.ReviewedProofs.All(item => item is { Version: 1, Source: { } } &&
                item.Source.Evidence.Single().Locator.Page == 1),
            $"Both reviewed same-preamble dates must authorize HS reliance without losing its original type citation: {title}.");
    }

    /// <summary>Keep a draft heading unresolved and reject its HS even when separately cited dates are approved.</summary>
    private static async Task VerifyDraftAsync(string title)
    {
        foreach (var period in new[] { string.Empty, Period + "\n" })
        {
            var page = $"{Issuer}\n{title}\n{period}{Row}";
            var (source, decision) = await AttemptAsync([page]);
            Check.Require(decision.Error == Errors.ProductRelianceUnavailable && source is
                { EligibleForReliance: false, Certificate: { EligibleForReliance: false, Restriction: "origin_type_unconfirmed" } } &&
                source.Certificate.ReviewedProofs.Count == (period.Length == 0 ? 0 : 2) &&
                source.Certificate.ReviewedProofs.All(proof => proof.Field is "validFrom" or "validTo"),
                $"A draft must not authorize HS reliance, regardless of review of its dates: {title}.");

            var receipt = Guid.NewGuid();
            var projection = await CandidateChecks.ProjectAsync(receipt, CandidateChecks.OcrResult(receipt, page));
            var ordinal = Enumerable.Range(0, projection.Assertions.Count)
                .Single(index => projection.Assertions[index].Field == CandidateFields.DocumentType);
            var row = projection.Assertions.Single(assertion => assertion.Field == CandidateFields.SuggestedHs).RowContext!;
            Check.Require(projection.Assertions[ordinal] is { Status: "unresolved", NormalizedValue: null, RowContext: null } observation &&
                observation.Evidence.Single().Excerpt == title && projection.IsDocumentHeaderAt(ordinal, row),
                "Expose the exact draft citation for the scoped physical row, without proposing it as an approved type.");
        }
    }

    /// <summary>Block a draft whether scoped to its row or ambiguous, without transferring the draft to an adjacent invoice row.</summary>
    private static async Task VerifyDraftScopeAsync()
    {
        const string draft = "Draft Certification of Origin";
        var table = $"Product | Line | Part | HS code | Document type\nALIAS-P | ALIAS-L | ALIAS-X | 8479.90 | {draft}\n" +
            "ALIAS-P | ALIAS-L | ALIAS-X | 8479.90 | Supplier Invoice";
        var (blocked, rejected) = await AttemptAsync([table], rowLine: 2);
        Check.Require(blocked.Certificate is { Restriction: "origin_type_unconfirmed" } &&
            rejected.Error == Errors.ProductRelianceUnavailable, "A draft's explicit type cell must gate its own physical row.");
        var (invoice, saved) = await AttemptAsync([table], rowLine: 3);
        Check.Require(invoice is { Certificate: null, EligibleForReliance: true } && saved.Value?.Version == 1,
            "An adjacent physical row identifying a supplier invoice must remain eligible for reviewed HS.");

        var page = $"{Issuer}\nDocument type: {draft}\n{Period}\n{Row}\n\nPart | HS code\nOTHER | 7326.90";
        var (ambiguous, unavailable) = await AttemptAsync([page], rowLine: 6);
        Check.Require(ambiguous.Certificate is { Restriction: "source_scope_conflict" } &&
            unavailable.Error == Errors.ProductRelianceUnavailable, "An unbound draft preamble must not qualify a nearby table.");
    }

    /// <summary>Publish the synthetic OCR pages, link their approved physical row, and send a fresh reliance operation.</summary>
    private static async Task<(ProductComparisonSource Source, ReviewResult<ProductRelianceDecision> Decision)> AttemptAsync(string[] pages,
        int? rowLine = null)
    {
        var originals = new ProductProofPublications();
        var ledger = new ProductProofTestLedger();
        var clock = new ProofClock();
        var rows = new ProductReviewRows(new ReviewSources(new ExtractEvidenceCandidates(originals)), originals);
        var queries = new ProductLineQueries(ledger, rows, clock);
        var create = new CreateProductLine(rows, ledger, clock);
        var link = new LinkProductSource(ledger, rows, queries, ledger, clock);
        var rely = new SaveProductReliance(ledger, queries, ledger, clock);
        var line = (await create.ExecuteAsync(new(Guid.NewGuid(), "Invented alias control.",
            new("ALIAS-P", "ALIAS-L", "ALIAS-X"), [], null), Actor, default)).Value!;
        var receipt = Guid.NewGuid();
        ledger.ReceiptHashes.Add(receipt, receipt.ToString());
        var source = await originals.ApproveAsync(receipt, CandidateChecks.OcrResult(receipt, pages), rowLine: rowLine);
        var linked = (await link.ExecuteAsync(line.Id, new(Guid.NewGuid(), "Invented source checked.", source), Actor, default)).Value!;
        var hs = linked.Comparisons.Single(item => item.Field == CandidateFields.SuggestedHs);
        var candidate = hs.Sources.Single();
        var decision = await rely.ExecuteAsync(line.Id, new(Guid.NewGuid(), hs.Field, hs.Revision, 0,
            "rely_on_source", "Invented evidence reviewed.", candidate.AssertionId), Actor, default);
        return (candidate, decision);
    }

    /// <summary>Use the synthetic review date for deterministic interval checks.</summary>
    private sealed class ProofClock : TimeProvider
    {
        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Instant;
    }
}
