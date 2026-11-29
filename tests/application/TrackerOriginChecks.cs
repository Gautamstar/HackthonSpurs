using System.Text.Json;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using static HackthonSpurs.Application.Tests.ProductProofPublications;

namespace HackthonSpurs.Application.Tests;

/// <summary>Exercise native scope, real product proof queries and value weighting against an isolated in-memory ledger.</summary>
internal sealed class TrackerOriginChecks
{
    private const string Product = "TRACK-P";
    private const string Row = "Product | Line | Part | HS code | Country of Origin\nTRACK-P | 10 | PIN-X | 8479.90 | Mexico";
    private readonly ProductProofPublications originals = new();
    private readonly ProductProofTestLedger ledger = new();
    private readonly TrackerClock clock = new();
    private readonly PrivateValueTrackerQueries tracker;
    private readonly CreateProductLine create;
    private readonly LinkProductSource link;
    private readonly SaveProductReliance rely;

    /// <summary>Compose the real tracker and product proof use cases with synthetic stored publications.</summary>
    private TrackerOriginChecks()
    {
        var rows = new ProductReviewRows(new ReviewSources(new ExtractEvidenceCandidates(originals)), originals);
        var products = new ProductLineQueries(ledger, rows, clock);
        tracker = new(new NativeBomProjection(originals), ledger, products, clock, TrackerObservationFixture.None);
        create = new(rows, ledger, clock);
        link = new(ledger, rows, products, ledger, clock);
        rely = new(ledger, products, ledger, clock);
    }

    /// <summary>Check linked proof, conflict and current reliance, withdrawal, expiry, and isolation from a second revision.</summary>
    internal static async Task RunAsync()
    {
        TrackerCoverageChecks.Run();
        await new TrackerOriginChecks().CurrentProofAsync();
    }

    /// <summary>Compare the same selected scope before and after current independent decisions.</summary>
    private async Task CurrentProofAsync()
    {
        // The legacy certificate's separately bound header reviews predate the actual link event.
        clock.Now = Instant.AddSeconds(1);
        Guid bom = Guid.NewGuid();
        var selection = new TrackerSelection(Product, "A", bom, null);
        var baselineSource = await originals.ApproveAsync(bom, Bom(bom, "A"));
        ledger.ReceiptHashes[bom] = bom.ToString();
        var scopes = (await tracker.ScopesAsync(bom, default)).Value!;
        Check.Require(scopes.Scopes.Single() is { ProductKey: Product, Revision: "A", Source.Cells.Count: 2 } &&
            (await tracker.ReadAsync(selection with { Revision = "B" }, default)).Value is
                { BomRevision: null, Lines.Count: 0, DenominatorComplete: false, EvidenceCoveragePercent: null },
            "Only the exact observed native scope is selectable; never substitute another revision.");

        var before = await GetAsync(selection);
        Check.Require(before is { TotalValue: 25m, UnknownOriginValue: 25m, EvidenceCoveragePercent: 0m, RegionalEvidencePercent: 0m } &&
            before.Lines.Single() is { OriginStatus: "unknown", ProofLineId: null, Supplier: "Invented Supplier" },
            "A complete BOM has a known value but neither a supplier name nor its own origin claim qualifies.");
        Check.Require(before.Lines.Single().SuggestedHs is { Value: "8479.90", Source: var hint } &&
            hint.DocumentId == bom && hint.Sheet == Product && hint.Cells.SequenceEqual(["K4", "K3"]),
            "The unreviewed documentary HS hint must retain the exact native value and heading coordinates.");

        var baseline = (await create.ExecuteAsync(new(Guid.NewGuid(), "Synthetic baseline.", null, null, baselineSource),
            Actor, default)).Value!;
        await LinkAsync(baseline.Id, "Document type: Supplier Invoice\nSupplier address: Canada\n" + Row);
        var unsupported = await GetAsync(selection);
        Check.Require(unsupported.Lines.Single() is { OriginStatus: "unknown", OriginProofs.Count: 0 } &&
            unsupported.UnknownOriginValue == 25m, "An invoice, HS citation and supplier address are not origin proof.");

        var qualified = await LinkAsync(baseline.Id,
            "Document type: Origin Certificate\nValid from: 2031-01-02\nValid to: 2031-01-03\n" + Row);
        var current = await GetAsync(selection);
        Check.Require(current is { RegionalValue: 25m, NonRegionalValue: 0m, UnknownOriginValue: 0m,
            EvidenceCoveragePercent: 100m, RegionalEvidencePercent: 100m } &&
            current.Lines.Single() is { OriginStatus: "regional", OriginCountry: "MX", OriginProofs.Count: 1 } &&
            current.Lines.Single().OriginProofs[0] is { Country: "MX", Version: 1, Field: CandidateFields.DeclaredOrigin },
            "Only the matching current reviewed certificate changes the regional and unknown buckets.");

        await ChangeProofAsync(selection, baseline.Id, qualified.Receipt);
        Guid nextBom = Guid.NewGuid();
        await originals.ApproveAsync(nextBom, Bom(nextBom, "B"));
        var nextRevision = await GetAsync(selection with { BomReceiptId = nextBom, Revision = "B" });
        Check.Require(nextRevision is { TotalValue: 25m, UnknownOriginValue: 25m } &&
            nextRevision.Lines.Single() is { ProofLineId: null, OriginStatus: "unknown" },
            "Same product, line, and part in another native receipt cannot inherit a former BOM row's proof.");
    }

    /// <summary>Use exact current proof decisions, invalidate a stale selection and re-evaluate time and withdrawals.</summary>
    private async Task ChangeProofAsync(TrackerSelection selection, Guid baseline, Guid qualified)
    {
        var competing = await LinkAsync(baseline,
            "Document type: Origin Certificate\nValid from: 2031-01-02\nValid to: 2031-01-03\n" +
            Row.Replace("Mexico", "China", StringComparison.Ordinal));
        var field = competing.Detail.Comparisons.Single(item => item.Field == CandidateFields.DeclaredOrigin);
        var mx = field.Sources.Single(item => item.DocumentId == qualified);
        var cn = field.Sources.Single(item => item.DocumentId == competing.Receipt);
        Check.Require((await GetAsync(selection)).Lines.Single() is { OriginIssue: "origin_conflict", OriginProofs.Count: 2 },
            "Conflicting eligible current claims are not settled by processing time.");
        var decision = await rely.ExecuteAsync(baseline, new(Guid.NewGuid(), field.Field, field.Revision, 0,
            "rely_on_source", "Synthetic source selection.", cn.AssertionId), Actor, default);
        Check.Require(decision.Value is not null && await GetAsync(selection) is
            { NonRegionalValue: 25m, RegionalValue: 0m, EvidenceCoveragePercent: 100m, RegionalEvidencePercent: 0m },
            "An administrator's current proof selection can resolve a documentary country disagreement.");
        originals.Review(competing.Receipt, cn.AssertionId, "accept");
        Check.Require((await GetAsync(selection)).Lines.Single() is { OriginIssue: "origin_conflict" },
            "Review changes invalidate the earlier conflict resolution even when the visible country did not change.");
        originals.Review(competing.Receipt, cn.AssertionId, "reject");
        Check.Require((await GetAsync(selection)).RegionalValue == 25m,
            "A withdrawn competing proof must not block the independently qualified remaining support.");
        clock.Now = new(2031, 1, 4, 0, 0, 0, TimeSpan.Zero);
        Check.Require(await GetAsync(selection) is { UnknownOriginValue: 25m, EvidenceCoveragePercent: 0m } &&
            (await GetAsync(selection)).Lines.Single() is { OriginStatus: "unknown", OriginProofs.Count: 0 },
            "The first expired UTC day removes documentary support without changing any material value.");
        clock.Now = Instant;
        originals.Review(qualified, mx.AssertionId, "reject");
        Check.Require((await GetAsync(selection)).Lines.Single() is { OriginStatus: "unknown", OriginProofs.Count: 0 },
            "Withdrawing current proof must immediately return the affected value to unknown.");
    }

    /// <summary>Get the current synthetic tracker or stop on an unexpected error for selection.</summary>
    private async Task<PrivateValueTracker> GetAsync(TrackerSelection selection) =>
        (await tracker.ReadAsync(selection, default)).Value ?? throw new InvalidOperationException("Tracker returned no view.");

    /// <summary>Publish invented source text, approve its located candidates and explicitly link its row.</summary>
    private async Task<(Guid Receipt, ProductLineDetail Detail)> LinkAsync(Guid baseline, string text)
    {
        var receipt = Guid.NewGuid();
        ledger.ReceiptHashes[receipt] = receipt.ToString();
        var reference = await originals.ApproveAsync(receipt, CandidateChecks.OcrResult(receipt, [text]));
        var result = await link.ExecuteAsync(baseline, new(Guid.NewGuid(), "Synthetic linked declaration.", reference), Actor, default);
        return (receipt, result.Value ?? throw new InvalidOperationException("Fixture did not link: " + result.Error));
    }

    /// <summary>Construct a factored native BOM reading with one synthetic line and its explicit finished-unit basis.</summary>
    internal static string Bom(Guid receipt, string revision)
    {
        string[][] rows = [[Product + " Invented bracket - Engineering BOM"], [$"Drawing DWG-1 Rev {revision} | Status: Released"],
            ["Line", "Input P/N", "Description", "Qty", "UoM", "Unit cost CAD", "Ext cost CAD", "Product", "Supplier",
                "Manufacturing Origin", "Suggested HS code"],
            ["10", "PIN-X", "Invented pin", "2", "EA", "12.5", "25", Product, "Invented Supplier", "Canada", "8479.90"],
            ["Costs in CAD per unit."]];
        return JsonSerializer.Serialize(new
        {
            documentId = receipt, version = Wire.Version, readerVersion = Wire.WorkbookVersion,
            fragments = rows.SelectMany((row, index) => row.Select((cell, column) => new
            {
                method = "native", text = cell, locator = new { kind = "cells", sheet = Product, range = $"{(char)('A' + column)}{index + 1}" },
                cell = new { kind = index == 3 && column is 0 or 3 or 5 or 6 ? "number" : "text", source = "literal" }
            })),
            workbook = new { sheets = new[] { new { name = Product, visibility = "visible" } } }
        });
    }

    /// <summary>Return a controlled UTC instant without changing the test host clock.</summary>
    private sealed class TrackerClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; }

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
