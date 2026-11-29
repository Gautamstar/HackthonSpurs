using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using static HackthonSpurs.Application.Tests.ApplicabilityOriginFixtures;

namespace HackthonSpurs.Application.Tests;

/// <summary>Exercise the symmetric provisional origin checks through real parsed cells and the application query boundary.</summary>
internal sealed class ApplicabilityPairedOriginChecks
{
    private readonly ApplicabilityOriginFixtures reads = new();
    private readonly ApplicabilityQueries query;

    /// <summary>Use real application matching and an isolated read adapter, with no stored links or authority.</summary>
    private ApplicabilityPairedOriginChecks()
    {
        var publications = new ProductProofPublications();
        var ledger = new ProductProofTestLedger();
        var clock = TimeProvider.System;
        var products = new ProductLineQueries(ledger,
            new ProductReviewRows(new ReviewSources(new ExtractEvidenceCandidates(publications)), publications), clock);
        var recorded = new ApplicabilityRecordedQueries(reads, ledger, publications, products, new NativeBomProjection(publications));
        query = new(reads, publications, ledger, recorded, clock);
    }

    /// <summary>Check contradictory and matching pairs, and retain prior handling of missing or incomparable evidence.</summary>
    internal static async Task RunAsync()
    {
        await new ApplicabilityPairedOriginChecks().MatchingAsync();
        await new ApplicabilityPairedOriginChecks().NoPairAsync(null, "Country of Origin", "China", Revision, false, null);
        await new ApplicabilityPairedOriginChecks().NoPairAsync("Canada", "Manufacturing Origin", "China", Revision, false, null);
        await new ApplicabilityPairedOriginChecks().NoPairAsync("Canada", "Country of Origin", "Unknown", Revision,
            false, ApplicabilityWire.OriginUnconfirmed);
        await new ApplicabilityPairedOriginChecks().NoPairAsync("Canada", "Country of Origin", "China", "R9",
            false, ApplicabilityWire.RevisionMismatch);
        await new ApplicabilityPairedOriginChecks().NoPairAsync("Canada", "Country of Origin", "China", Revision, true, null);
        await new ApplicabilityPairedOriginChecks().NoPairAsync("Unknown", "Country of Origin", "China", Revision, false, null);
    }

    /// <summary>Check the same explicitly cited declaration conflict and agreement from both read directions.</summary>
    private async Task MatchingAsync()
    {
        Guid bom = Guid.NewGuid(), certificates = Guid.NewGuid();
        var input = reads.Store(bom, Bom(bom), 4);
        var publication = Declaration(certificates, second: "Canada");
        var conflict = reads.Store(certificates, publication, 2);
        var agreement = reads.Store(certificates, publication, 3);
        foreach (var (from, to, equal, first, second) in new[]
        {
            (input, conflict, false, "K4", "E2"), (conflict, input, false, "E2", "K4"),
            (input, agreement, true, "K4", "E3"), (agreement, input, true, "E3", "K4")
        })
        {
            var view = await ResolveAsync(from);
            var hit = view.Suggestions.Single(item => item.Target.RowKey == to.Reference.RowKey);
            Check.Require(hit.State == (equal ? ApplicabilityWire.Candidate : ApplicabilityWire.Restricted) &&
                hit.Reasons.Contains(ApplicabilityWire.OriginConflict) == !equal && hit.Reasons.Contains(ApplicabilityWire.NotConfirmed),
                "A conflicting pair cannot remain a candidate; the observed agreeing control never becomes authority.");
            var cited = hit.Checks.Single(item => item.Field == CandidateFields.DeclaredOrigin);
            Check.Require(cited.Equal == equal && cited.Source is [var left] && cited.Target is [var right] &&
                left.Locator.Range == first && right.Locator.Range == second &&
                left.Locator.Sheet == from.Reference.Locator.Sheet && right.Locator.Sheet == to.Reference.Locator.Sheet,
                "Both directions cite exact value cells, not neighboring data cells or headers.");
        }
    }

    /// <summary>Do not compare different semantics, absent, unresolved, off-row or differently scoped documentary origins.</summary>
    private async Task NoPairAsync(string? material, string label, string? offered, string revision, bool move, string? restriction)
    {
        Guid bom = Guid.NewGuid(), certificate = Guid.NewGuid();
        var input = reads.Store(bom, Bom(bom, material, label), 4);
        var source = reads.Store(certificate, Declaration(certificate, offered, revision), 2);
        if (move)
        {
            source = source with { Fields = source.Fields.Select(field => field.Field != CandidateFields.DeclaredOrigin ? field :
                field with { Evidence = field.Evidence.Select(evidence => evidence with
                { Locator = evidence.Locator with { Row = 7 } }).ToArray() }).ToArray() };
            reads.Replace(source);
        }
        foreach (var direction in new[] { input, source })
        {
            var hit = (await ResolveAsync(direction)).Suggestions.Single();
            Check.Require(!hit.Checks.Any(check => check.Field is CandidateFields.DeclaredOrigin or CandidateFields.ManufacturingOrigin) &&
                hit.State == (restriction is null ? ApplicabilityWire.Candidate : ApplicabilityWire.Restricted) &&
                (restriction is null || hit.Reasons.Contains(restriction)),
                "Absence or incompatible semantics cannot manufacture a pair or relax an existing restriction.");
        }
    }

    /// <summary>Run the application applicability read without any manufactured or stored links.</summary>
    private async Task<ApplicabilityView> ResolveAsync(ApplicabilityRow row)
    {
        var reference = row.Reference;
        var result = (await query.ExecuteAsync(reference.DocumentId, reference.RowKey, reference.ProjectionVersion, default)).Value!;
        Check.Require(result.RecordedUses.Count == 0, "Provisional checks never create tracked uses.");
        return result;
    }
}
