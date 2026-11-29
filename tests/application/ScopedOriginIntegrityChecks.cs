using System.Text.Json;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using static HackthonSpurs.Application.Tests.ProductProofPublications;

namespace HackthonSpurs.Application.Tests;

/// <summary>Falsify automatic origin proof after an independently cited but unselected origin claim changes.</summary>
internal sealed class ScopedOriginIntegrityChecks
{
    private const string Product = "TRACK-P";
    private readonly ProductProofPublications originals = new();
    private readonly ProductProofTestLedger ledger = new();
    private readonly ProductLineQueries products;
    private readonly PrivateValueTrackerQueries tracker;
    private readonly CreateProductLine create;
    private readonly LinkProductSource link;
    private readonly CandidateReviewQueries review;

    /// <summary>Compose the real product, source review and weighted native tracker projections across synthetic adapters.</summary>
    private ScopedOriginIntegrityChecks()
    {
        var clock = new ProofClock();
        var reviewSources = new ReviewSources(new ExtractEvidenceCandidates(originals));
        var rows = new ProductReviewRows(reviewSources, originals);
        products = new(ledger, rows, clock);
        tracker = new(new NativeBomProjection(originals), ledger, products, clock, TrackerObservationFixture.None);
        create = new(rows, ledger, clock);
        link = new(ledger, rows, products, ledger, clock);
        review = new(reviewSources, originals);
    }

    /// <summary>Run the synthetic base counterexample through the application projections and decision ledger.</summary>
    internal static Task RunAsync() => new ScopedOriginIntegrityChecks().CompetingReviewAsync();

    /// <summary>Exercise withdrawal/renewal and later contradiction of the independent manufacturing-origin cell.</summary>
    private async Task CompetingReviewAsync()
    {
        Guid bom = Guid.NewGuid(), source = Guid.NewGuid();
        ledger.ReceiptHashes[bom] = bom.ToString();
        ledger.ReceiptHashes[source] = source.ToString();
        var baseline = await originals.ApproveAsync(bom, TrackerOriginChecks.Bom(bom, "A"), CandidateFields.ManufacturingOrigin);
        var line = (await create.ExecuteAsync(new(Guid.NewGuid(), "Invented exact material.", null, null, baseline), Actor, default)).Value!;
        var sourceRef = await originals.ApproveAsync(source, Declaration(source), CandidateFields.ManufacturingOrigin);
        var view = (await review.ListAsync(source, 0, 50, default)).Value!;
        var declared = view.Items.Single(item => item.Source.Field == CandidateFields.DeclaredOrigin);
        var other = view.Items.Single(item => item.Source.Field == CandidateFields.ManufacturingOrigin);
        Check.Require(declared.Version == 1 && other.Version == 0 &&
            declared.Source.Evidence[0].Locator.Range == "E2" && other.Source.Evidence[0].Locator.Range == "L2",
            "The declaration must have two independent immutable origin cells, with only E2 initially approved.");
        var associated = (await link.ExecuteAsync(line.Id, new(Guid.NewGuid(), "Approved exact initial origin.", sourceRef), Actor, default)).Value!;
        var root = associated.Links.Single();
        var locator = new ObservationLocator(Wire.Cells, Sheet: Product, Range: "A4", Row: 4);
        line = ledger.ScopeForReadFixture(line, new(Guid.NewGuid(), bom, ObservationQueue.Version, Product, Product,
            "A", new string('0', 64), Product + "/4", locator, true));
        var selection = new TrackerSelection(Product, "A", bom, null);
        Check.Require((await ValueAsync(selection)).EvidenceCoveragePercent == 100m, "The initially selected origin is qualified.");

        originals.Review(source, declared.AssertionId, ReviewLexicon.Reject);
        originals.Review(source, declared.AssertionId, ReviewLexicon.Accept);
        Check.Require((await ValueAsync(selection)).EvidenceCoveragePercent == 0m, "An unchanged reapproval is not its own link.");
        var child = root with
        {
            Id = Guid.NewGuid(), OperationId = Guid.NewGuid(), RenewedFrom = root.Id, Reason = "Fixture of immutable scope renewal.",
            Source = sourceRef with { Assertions = sourceRef.Assertions.Select(pin => pin.AssertionId == declared.AssertionId
                ? pin with { Version = 3 } : pin).ToArray() }
        };
        ledger.AppendRenewalForReadFixture(line.Id, child);
        var ready = (await products.DetailAsync(line.Id, default)).Value!;
        var comparison = ready.Comparisons.Single(item => item.Field == CandidateFields.DeclaredOrigin);
        var selected = new ProductRelianceDecision(1, Guid.NewGuid(), comparison.Field, comparison.Revision,
            ProductWire.RelyOnSource, "Select the current exact E2 origin.", declared.AssertionId, Actor, Instant,
            comparison.Baseline, comparison.Sources, comparison.BaselineEligibleForReliance, comparison.BaselineRestriction, child.Id);
        await ledger.AppendDecisionAsync(line.Id, selected, "", default);
        Check.Require(
            (await ValueAsync(selection)).Lines.Single() is { OriginCountry: "MX", OriginProofs.Count: 1 },
            "Only one current renewed lineage is authorized; the original record cannot supply a second proof.");

        originals.Review(source, other.AssertionId, ReviewLexicon.Correct, "CN", decidedAt: Instant.AddSeconds(2));
        var changed = (await products.DetailAsync(line.Id, default)).Value!;
        var previous = changed.Comparisons.Single(item => item.Field == comparison.Field);
        var competing = changed.Comparisons.Single(item => item.Field == CandidateFields.ManufacturingOrigin);
        Check.Require(previous.Sources.Any(item => item.Value == "MX") && competing.Sources.Any(item => item.Value == "CN"),
            "Both separately cited current compared claims stay visible after correction.");
        Check.Require(previous is { Decision: null, History.Count: 1 } && previous.Revision != comparison.Revision,
            "A changed competing origin basis must stale the old scoped reliance without editing that decision.");
        Check.Require((await ValueAsync(selection)) is { EvidenceCoveragePercent: 0m } unknown &&
            unknown.Lines.Single() is { OriginCountry: null, OriginIssue: "origin_conflict" },
            "An unselected competing reviewed country can prevent current origin credit, but cannot contribute authority.");
        Check.Require(changed.TrackerOriginAuthorizations.Count == 4 && changed.TrackerOriginAuthorizations.All(item =>
                !item.Eligible && item.Restriction == TrackerWire.OriginConflict) &&
            previous.History.Single() == selected,
            "The current conflict fences both citations/ancestry without overwriting existing reliance.");
        Check.Require(competing.Sources.All(item => item.Source.Evidence[0].Locator.Range == "L2"),
            "Disallow authority but keep the physical competing source citation visible.");

        originals.Review(source, other.AssertionId, ReviewLexicon.Accept, decidedAt: Instant.AddSeconds(2));
        var cleared = (await products.DetailAsync(line.Id, default)).Value!;
        var clear = cleared.Comparisons.Single(item => item.Field == comparison.Field);
        Check.Require(clear.Decision is null && clear.Revision != comparison.Revision &&
            (await ValueAsync(selection)) is { EvidenceCoveragePercent: 0m },
            "A fresh agreeing review does not reactivate the former decision even after the immediate contradiction clears.");
        Check.Require(cleared.TrackerOriginAuthorizations.Where(item => item.Eligible).ToArray() is [var current] &&
            current.LinkId == child.Id && current.AssertionId == declared.AssertionId,
            "The previously reviewed but unselected manufacturing cell does not itself become authorization.");

        var reaffirmed = selected with { Version = 2, OperationId = Guid.NewGuid(), Revision = clear.Revision,
            ComparedSources = clear.Sources, Reason = "New choice on the current cited cross-origin basis." };
        await ledger.AppendDecisionAsync(line.Id, reaffirmed, "", default);
        Check.Require((await ValueAsync(selection)) is { EvidenceCoveragePercent: 100m } restored &&
            restored.Lines.Single() is { OriginCountry: "MX", OriginProofs: [var proof] } &&
            proof.Version == 3 && proof.AssertionId == declared.AssertionId,
            "Only a new explicit current authority decision can restore the originally authorized lineage.");

        originals.Review(source, other.AssertionId, ReviewLexicon.Reject, decidedAt: Instant.AddSeconds(2));
        Check.Require((await ValueAsync(selection)).EvidenceCoveragePercent == 0m &&
            (await products.DetailAsync(line.Id, default)).Value!.Comparisons.Single(item => item.Field == comparison.Field)
                is { Decision: null, History.Count: 2 },
            "A rejected competing claim still carries its later review head; old field-local decisions cannot resurface.");
    }

    /// <summary>Read the real material tracker for the selected synthetic native receipt and revision.</summary>
    private async Task<PrivateValueTracker> ValueAsync(TrackerSelection selection) =>
        (await tracker.ReadAsync(selection, default)).Value!;

    /// <summary>Store a native synthetic declaration with physically separate origin cells and reviewed validity metadata.</summary>
    private static string Declaration(Guid receipt)
    {
        const string sheet = "Fictional declaration";
        string[][] rows = [["Product", "Revision", "Line", "Part", "Country of Origin", "Document Type", "Valid From", "Valid To", "Supplier", "Supplier ID", "Lot", "Manufacturing Origin"],
            [Product, "A", "10", "PIN-X", "Mexico", "Supplier Declaration", "2031-01-02", "2031-01-03", "Invented Supplier", "FICT-1", "LOT-1", "Mexico"]];
        return JsonSerializer.Serialize(new
        {
            documentId = receipt, version = Wire.Version, readerVersion = Wire.WorkbookVersion,
            fragments = rows.SelectMany((row, index) => row.Select((cell, column) => new
            {
                method = "native", text = cell, locator = new { kind = "cells", sheet, range = $"{(char)('A' + column)}{index + 1}" },
                cell = new { kind = "text", source = "literal" }
            })),
            workbook = new { sheets = new[] { new { name = sheet, visibility = "visible" } } }
        });
    }

    /// <summary>Fix the effective date within the fictional supplier-declaration validity period.</summary>
    private sealed class ProofClock : TimeProvider
    {
        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Instant.AddSeconds(3);
    }
}
