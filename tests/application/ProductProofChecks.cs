using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using static HackthonSpurs.Application.Tests.ProductProofPublications;

namespace HackthonSpurs.Application.Tests;

internal static class ProductProofChecks
{
    /// <summary>Exercise private line baselines, exact source association and justified reliance via public application ports.</summary>
    internal static async Task RunAsync()
    {
        var originals = new ProductProofPublications();
        var ledger = new ProductProofTestLedger();
        var clock = new ProofClock();
        var rows = new ProductReviewRows(new ReviewSources(new ExtractEvidenceCandidates(originals)), originals);
        var query = new ProductLineQueries(ledger, rows, clock);
        var create = new CreateProductLine(rows, ledger, clock);
        var link = new LinkProductSource(ledger, rows, query, ledger, clock);
        var rely = new SaveProductReliance(ledger, query, ledger, clock);

        var workbook = Guid.NewGuid();
        ledger.ReceiptHashes[workbook] = workbook.ToString();
        var bom = await originals.ApproveAsync(workbook, Workbook(workbook));
        var initial = new ProductCreateInput(Guid.NewGuid(), "Synthetic workbook reviewed.", null, null, bom);
        var partial = initial with { Source = bom with { Assertions = bom.Assertions.Take(1).ToArray() } };
        Check.Require((await create.ExecuteAsync(partial, Actor, default)).Error == Errors.ProductSourceUnconfirmed,
            "Authorization of a workbook line must pin the identity reviews that the administrator actually observed.");
        var baseline = (await create.ExecuteAsync(initial, Actor, default)).Value!;
        Check.Require(baseline is { Basis: "workbook", Identity: { ProductId: "PROD-1", LineId: "LINE-1", PartId: "PART-1" } } &&
            baseline.Location is { Sheet: "BOM", Row: 2, HeaderRow: 1, FirstColumn: 1 } &&
            baseline.Source!.Assertions.Count >= 5 && baseline.Values.Any(value => value is { Field: "netMass", Unit: "kg" } &&
                value.Source?.Evidence[0].Locator.Range == "F2"),
            "The durable native baseline must retain its actual identity references and reviewed value citations.");
        Check.Require((await create.ExecuteAsync(initial, Actor, default)).Value?.Id == baseline.Id &&
            (await create.ExecuteAsync(initial, Guid.NewGuid(), default)).Error == Errors.ProductOperationConflict,
            "A baseline retry only restores the original operation for the same authenticated actor.");

        var bad = await ReceiptAsync(originals, ledger, Table("PROD-1", "LOT-X", "7318.15", "Canada"));
        var omitted = bad with { Assertions = bad.Assertions.Where((_, index) => index != 3).ToArray() };
        Check.Require((await link.ExecuteAsync(baseline.Id, Link(omitted), Actor, default)).Error == Errors.ProductSourceUnconfirmed,
            "Omitting the contradictory reviewed lot from the input cannot hide its located known key.");
        var qualified = await ReceiptAsync(originals, ledger, "Supplier declaration\nValid to: 2031-01-02\n" +
            Table("PROD-1", "LOT-1", "7326.90", "Mexico"));
        var linked = (await link.ExecuteAsync(baseline.Id, Link(qualified), Actor, default)).Value!;
        var hs = Find(linked, "suggestedHs");
        var origin = Find(linked, "manufacturingOrigin");
        Check.Require(hs.Status == "conflict" && hs.Baseline?.Value == "7318.15" && hs.Sources.Single() is
            { Value: "7326.90", EligibleForReliance: true, ActorId: var reviewer } && reviewer == Actor &&
            origin.Sources.Single() is { EligibleForReliance: true, Restriction: null } &&
            linked.Links.Single() is { DocumentType: "supplier_declaration", ValidTo: "2031-01-02" },
            "Documented row metadata qualifies origin only within its proven source scope and validity.");
        Check.Require(hs.BaselineEligibleForReliance, "A compatible, accepted workbook citation can support reliance.");

        var unsupportedBaseline = new ProductRelianceInput(Guid.NewGuid(), origin.Field, origin.Revision, 0,
            "keep_baseline", "Invented unqualified workbook control.", null);
        Check.Require(origin.Baseline is { Value: "CA" } && !origin.BaselineEligibleForReliance &&
            (await rely.ExecuteAsync(baseline.Id, unsupportedBaseline, Actor, default)).Error == Errors.ProductRelianceUnavailable,
            "Keeping an indicative origin baseline must not bypass the documentary proof requirements.");

        var input = new ProductRelianceInput(Guid.NewGuid(), hs.Field, hs.Revision, 0,
            "rely_on_source", "Invented candidate reviewed.", hs.Sources.Single().AssertionId);
        var saved = (await rely.ExecuteAsync(baseline.Id, input, Actor, default)).Value!;
        Check.Require(saved.Version == 1 && saved.ComparedSources.Single().Source.RawValue == "7326.90" &&
            saved.ComparedBaseline?.Source?.Evidence[0].Locator.Range == "H2",
            "Reliance must freeze both competing citations without replacing either original.");
        Check.Require((await rely.ExecuteAsync(baseline.Id, input with { OperationId = Guid.NewGuid() }, Actor, default)).Error ==
            Errors.ProductVersionConflict, "Separate operations cannot win the same reliance version.");
        originals.Review(qualified.DocumentId, input.AssertionId!, "correct", "7318.15");
        linked = (await query.DetailAsync(baseline.Id, default)).Value!;
        hs = Find(linked, hs.Field);
        Check.Require(hs.Status == "match" && hs.Decision is null && hs.History.Single() == saved &&
            hs.Sources.Single().Version == 2 && hs.Sources.Single().Source.RawValue == "7326.90",
            "A correction must reopen stale reliance while retaining the original assertion and decision.");
        Check.Require((await rely.ExecuteAsync(baseline.Id, input, Actor, default)).Value == saved &&
            (await query.HistoryAsync(baseline.Id, hs.Field, 0, 1, default)).Value?.Single() == saved,
            "Historical decision replay and the history endpoint must expose the same event.");
        originals.Review(workbook, hs.Baseline!.AssertionId!, "correct", "7326.90");
        hs = Find((await query.DetailAsync(baseline.Id, default)).Value!, hs.Field);
        var keepWorkbook = new ProductRelianceInput(Guid.NewGuid(), hs.Field, hs.Revision, 1, "keep_baseline", "Cited correction reviewed.", null);
        Check.Require((await rely.ExecuteAsync(baseline.Id, keepWorkbook, Actor, default)).Value is
            { ComparedBaselineEligibleForReliance: true, ComparedBaseline: { Value: "7326.90", Version: 2, Source: not null } },
            "A qualified, corrected workbook value can be relied on with its current citation and version.");
        clock.Now = Instant.AddDays(1);
        linked = (await query.DetailAsync(baseline.Id, default)).Value!;
        origin = Find(linked, "manufacturingOrigin");
        Check.Require(origin.Sources.Single() is { EligibleForReliance: false, Restriction: "source_expired" } &&
            (await rely.ExecuteAsync(baseline.Id, input with { OperationId = Guid.NewGuid(), Field = origin.Field,
                Revision = origin.Revision, AssertionId = origin.Sources.Single().AssertionId }, Actor, default)).Error ==
            Errors.ProductRelianceUnavailable, "Explicit expired validity is not reliable origin proof.");
        await ClassificationOnlyAsync(originals, ledger, create, link, query);
        await SourcesWithoutBaselineAsync(originals, ledger, create, link, clock);
        await ManualBaselineAsync(originals, ledger, create, link, query, rely);
    }

    /// <summary>Keep a manual value comparable but reject reliance both before and after adding documentary evidence.</summary>
    private static async Task ManualBaselineAsync(ProductProofPublications originals, ProductProofTestLedger ledger,
        CreateProductLine create, LinkProductSource link, ProductLineQueries query, SaveProductReliance rely)
    {
        var manual = new ProductCreateInput(Guid.NewGuid(), "Explicit reference.", new("PROD-M", "LINE-1", "PART-1"),
            [new("suggestedHs", "7318.15")], null);
        var id = (await create.ExecuteAsync(manual, Actor, default)).Value!.Id;
        var hs = Find((await query.DetailAsync(id, default)).Value!, "suggestedHs");
        var keep = new ProductRelianceInput(Guid.NewGuid(), hs.Field, hs.Revision, 0, "keep_baseline", "Uncited reference.", null);
        var rejected = await rely.ExecuteAsync(id, keep, Actor, default);
        Check.Require(rejected.Error == Errors.ProductRelianceUnavailable,
            "An uncited manual HS cannot be kept as documentary reliance even with zero sources.");
        Check.Require(hs is { Status: "insufficient", Sources.Count: 0, Baseline: { Value: "7318.15", Source: null } } &&
            !hs.BaselineEligibleForReliance && hs.BaselineRestriction == "manual_baseline_uncited",
            "An uncited manual HS must remain visible as a reference and explain its reliance restriction.");
        var source = await ReceiptAsync(originals, ledger, Table("PROD-M", "LOT-1", "7326.90", "Canada"));
        hs = Find((await link.ExecuteAsync(id, Link(source), Actor, default)).Value!, hs.Field);
        Check.Require(hs is { Status: "conflict", BaselineEligibleForReliance: false, History.Count: 0 } &&
            hs.Sources.Single().EligibleForReliance && (await rely.ExecuteAsync(id, keep with { Revision = hs.Revision }, Actor, default)).Error ==
            Errors.ProductRelianceUnavailable, "A documentary source compares against, but does not qualify, the manual baseline.");
    }

    /// <summary>Test two independent sources without baseline values and refuse conflicting extra lot scopes.</summary>
    private static async Task SourcesWithoutBaselineAsync(ProductProofPublications originals, ProductProofTestLedger ledger,
        CreateProductLine create, LinkProductSource link, ProofClock clock)
    {
        clock.Now = Instant;
        var manual = new ProductCreateInput(Guid.NewGuid(), "Explicit test baseline.", new("PROD-2", "LINE-1", "PART-1"), [], null);
        var existing = (await create.ExecuteAsync(manual, Actor, default)).Value!;
        var first = await ReceiptAsync(originals, ledger, Table("PROD-2", "LOT-1", "7318.15", "Canada"));
        var second = await ReceiptAsync(originals, ledger, Table("PROD-2", "LOT-1", "7326.90", "Mexico"),
            "Document type: Origin Certificate\nValid to: 2035-12-31");
        var differentLot = await ReceiptAsync(originals, ledger, Table("PROD-2", "LOT-2", "7318.15", "Canada"));
        var initial = (await link.ExecuteAsync(existing.Id, Link(first), Actor, default)).Value!;
        Check.Require(Find(initial, "suggestedHs").Status == "insufficient",
            "A sole approved source cannot make a cross-source comparison without a baseline value.");
        var compared = (await link.ExecuteAsync(existing.Id, Link(second), Actor, default)).Value!;
        var origin = Find(compared, "manufacturingOrigin");
        Check.Require(Find(compared, "suggestedHs") is { Baseline: null, Status: "conflict" } &&
            origin is { Status: "conflict", Sources.Count: 2 } &&
            origin.Sources.All(value => !value.EligibleForReliance && value.Restriction == "origin_type_unconfirmed"),
            "Independent same-basis sources can disagree indicatively, but another page cannot supply origin validity or type.");
        compared = (await link.ExecuteAsync(existing.Id, Link(differentLot), Actor, default)).Value!;
        var hs = Find(compared, "suggestedHs");
        Check.Require(hs.Status == "insufficient" && hs.Sources.Count == 3 &&
            hs.Sources.All(value => !value.EligibleForReliance && value.Restriction == "source_scope_conflict"),
            "A baseline that omits a lot must not compare mutually conflicting known lot scopes.");
    }

    /// <summary>Exercise opt-in classification, its human approval gate, origin exclusion and invalidation by ambiguity.</summary>
    private static async Task ClassificationOnlyAsync(ProductProofPublications originals, ProductProofTestLedger ledger,
        CreateProductLine create, LinkProductSource link, ProductLineQueries query)
    {
        var manual = new ProductCreateInput(Guid.NewGuid(), "Checked reference.", new("PROD-Q", "LINE-Q", "PART-Q"), [], null);
        var id = (await create.ExecuteAsync(manual, Actor, default)).Value!.Id;
        var first = await ReceiptAsync(originals, ledger, "Part | HS code | Manufacturing Origin\nPART-Q | 8479.90 | Canada");
        var second = await ReceiptAsync(originals, ledger, "Part | HS code\nPART-Q | 8412.90");
        var limited = Link(first) with { UniquePartHsOnly = true };
        Check.Require((await link.ExecuteAsync(id, Link(first), Actor, default)).Error == Errors.ProductSourceUnconfirmed &&
            (await link.ExecuteAsync(id, limited with { Source = first with { Assertions = [first.Assertions[0]] } }, Actor, default))
                .Error == Errors.ProductSourceUnconfirmed, "A part alone or an implicit part-only link cannot authorize HS.");
        var one = (await link.ExecuteAsync(id, limited, Actor, default)).Value!;
        Check.Require(Find(one, "suggestedHs").Status == "insufficient" && !Find(one, "manufacturingOrigin").Sources.Any(),
            "The limited link does not authorize origin or establish a conflict with only one receipt.");
        var two = (await link.ExecuteAsync(id, Link(second) with { UniquePartHsOnly = true }, Actor, default)).Value!;
        Check.Require(Find(two, "suggestedHs") is { Status: "conflict", Sources.Count: 2 }, "Compare the two reviewed HS values.");
        originals.Review(second.DocumentId, second.Assertions.Last().AssertionId, "reject");
        var rejected = (await query.DetailAsync(id, default)).Value!;
        Check.Require(Find(rejected, "suggestedHs").Status == "insufficient", "Rejecting the current HS withdraws its proof.");
        var dup = manual with { OperationId = Guid.NewGuid(), Identity = new("PROD-OTHER", "LINE-OTHER", "part-q") };
        Check.Require((await create.ExecuteAsync(dup, Actor, default)).Value is not null &&
            (await query.DetailAsync(id, default)).Value!.Links.All(item => !item.Active),
            "A second reference bearing even a case variant of the part invalidates limited links.");
    }

    /// <summary>Create and independently approve a receipt from synthetic explicit OCR pages.</summary>
    private static Task<ProductSourceRef> ReceiptAsync(ProductProofPublications originals, ProductProofTestLedger ledger,
        params string[] pages)
    {
        var id = Guid.NewGuid();
        ledger.ReceiptHashes[id] = id.ToString();
        return originals.ApproveAsync(id, CandidateChecks.OcrResult(id, pages));
    }

    /// <summary>Build a single explicit invented table with fixed line/part/supplier and test-selected other values.</summary>
    private static string Table(string product, string lot, string hs, string origin) =>
        $"Product | Line | Part | Lot | Supplier ID | HS code | Manufacturing Origin\n{product} | LINE-1 | PART-1 | {lot} | SUP-1 | {hs} | {origin}";

    /// <summary>Select the comparison for a known supported field from detail.</summary>
    private static ProductComparison Find(ProductLineDetail detail, string field) => detail.Comparisons.Single(item => item.Field == field);

    /// <summary>Start an explicit operation linking source to a baseline from invented data.</summary>
    private static ProductLinkInput Link(ProductSourceRef source) => new(Guid.NewGuid(), "Invented row checked.", source);

    /// <summary>Provide a deterministic UTC validity date independently of the running environment.</summary>
    private sealed class ProofClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = Instant;

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
