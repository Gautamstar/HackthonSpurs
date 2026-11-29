using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Use only current, attributable origin claims on a baseline anchored to the selected BOM.</summary>
internal static class TrackerOriginEvidence
{
    /// <summary>Verify the immutable baseline against the input's exact physical row and every native identity key present.</summary>
    internal static bool Matches(TrackerSelection selection, ValueTrackerInput input, ProductLine baseline) =>
        ProductScopeEvidence.Matches(baseline, selection) &&
        input.LineId is not null && input.PartId is not null && baseline.Basis == ProductWire.Workbook &&
        baseline.Source?.DocumentId == selection.BomReceiptId && input.Source.DocumentId == selection.BomReceiptId &&
        baseline.Location is { } location && location.Sheet == input.Source.Sheet &&
        location.Row == input.Row && location.HeaderRow == input.HeaderRow && location.FirstColumn == input.Block &&
        baseline.Identity.ProductId == selection.ProductKey && baseline.Identity.LineId == input.LineId &&
        baseline.Identity.PartId == input.PartId && baseline.Identity.LotId == input.LotId &&
        baseline.Identity.SupplierId == input.SupplierId;

    /// <summary>Resolve a country from independently qualified, currently reviewed linked source claims for detail.</summary>
    internal static TrackerOrigin Resolve(TrackerSelection selection, ProductLineDetail? detail)
    {
        if (detail is not { BaselineActive: true }) return Unknown(TrackerWire.OriginUnlinked, []);
        if (detail.DeclaredOriginConflict is { ReviewedVersion: null })
            return Unknown(TrackerWire.OriginBomReviewRequired, []);
        List<TrackerOriginProof> proofs = [];
        bool pairedDisagreementResolved = false;
        List<string> restrictions = [];
        List<string> unsettled = [];
        bool unresolved = false;
        bool opposingBasisChanged = false;
        bool scoped = detail.Line.Scope is not null;
        var authority = detail.TrackerOriginAuthorizations.ToDictionary(
            item => (item.LinkId, item.AssertionId, item.Version));
        var previouslySelected = detail.Links.SelectMany(link =>
            link.Source.Assertions.Select(pin => (link.Id, pin.AssertionId))).ToHashSet();
        foreach (var comparison in detail.Comparisons.Where(item =>
            item.Field is CandidateFields.DeclaredOrigin or CandidateFields.ManufacturingOrigin))
        {
            var independent = comparison.Sources.Where(source =>
                source.DocumentId != selection.BomReceiptId && source.DocumentId != selection.CostingReceiptId).ToArray();
            restrictions.AddRange(independent.Select(source =>
                authority.GetValueOrDefault((source.LinkId, source.AssertionId, source.Version))?.Restriction ?? source.Restriction)
                .OfType<string>());
            var qualified = independent.Where(source => source.EligibleForReliance &&
                authority.GetValueOrDefault((source.LinkId, source.AssertionId, source.Version)) is { Eligible: true }).ToArray();
            if (scoped)
            {
                opposingBasisChanged |= comparison.OpposingOriginDecisionStale;
                // A current reviewed contradiction can block proof; it never supplies authority for another country.
                unsettled.AddRange(independent.Where(source => source.EligibleForReliance &&
                    authority.GetValueOrDefault((source.LinkId, source.AssertionId, source.Version)) is not { Eligible: true })
                    .Select(source => source.Value));
            }
            if (detail.DeclaredOriginConflict is { } conflict && comparison.Field == CandidateFields.DeclaredOrigin)
                pairedDisagreementResolved = ProductDeclaredOriginPolicy.Resolves(conflict, comparison, qualified);
            var current = comparison.Decision;
            if (current?.Action == ProductWire.Unresolved)
            {
                unresolved = true;
                continue;
            }
            if (current?.Action == ProductWire.RelyOnSource)
            {
                var chosen = qualified.Where(source => source.AssertionId == current.AssertionId &&
                    (current.SelectedLinkId is null || current.SelectedLinkId == source.LinkId)).ToArray();
                if (chosen.Length != 1) unresolved = true;
                qualified = chosen;
            }
            else if (current?.Action == ProductWire.KeepBaseline && qualified.Length > 0)
            {
                // A BOM baseline is not independent documentary origin, even if an operator kept it in Products.
                unresolved = true;
                continue;
            }
            else
            {
                // A superseded but still approved prior choice cannot contribute value. It also cannot make a known
                // disagreement disappear or let a different country silently take over without an explicit decision.
                unsettled.AddRange(independent.Where(source => source.EligibleForReliance &&
                    previouslySelected.Contains((source.LinkId, source.AssertionId))).Select(source => source.Value));
            }
            proofs.AddRange(qualified.Select(source => new TrackerOriginProof(source.DocumentId, source.AssertionId,
                source.Version, comparison.Field, source.Value, source.Source)));
        }

        if (detail.DeclaredOriginConflict is not null && !pairedDisagreementResolved)
            return Unknown(TrackerWire.OriginConflict, []);
        var countries = proofs.Select(proof => proof.Country).Distinct(StringComparer.Ordinal).ToArray();
        if (scoped && restrictions.Contains(TrackerWire.OriginConflict))
            return Unknown(TrackerWire.OriginConflict, proofs);
        if (!scoped && unresolved) return Unknown(TrackerWire.OriginUnresolved, proofs);
        if (countries.Length > 0 && countries.Concat(unsettled).Distinct(StringComparer.Ordinal).Skip(1).Any())
            return Unknown(TrackerWire.OriginConflict, proofs);
        if (opposingBasisChanged) return Unknown(TrackerWire.OriginUnresolved, []);
        if (unresolved) return Unknown(TrackerWire.OriginUnresolved, proofs);
        if (countries.Length == 0)
            return Unknown(restrictions.Distinct(StringComparer.Ordinal).Take(2).ToArray() is [var restriction]
                ? restriction : TrackerWire.OriginProofUnavailable, []);
        var country = countries[0];
        return new(country is TrackerWire.Canada or TrackerWire.Mexico or TrackerWire.UnitedStates
            ? TrackerWire.Regional : TrackerWire.NonRegional, country, null, proofs);
    }

    /// <summary>Report unknown without putting an unqualified country in a value bucket.</summary>
    private static TrackerOrigin Unknown(string issue, IReadOnlyList<TrackerOriginProof> proofs) =>
        new(TrackerWire.Unknown, null, issue, proofs);
}
