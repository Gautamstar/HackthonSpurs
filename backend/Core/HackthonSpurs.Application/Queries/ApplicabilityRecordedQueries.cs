using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Resolve recorded links and recheck their exact tracker scope and pinned review versions without editing either.</summary>
/// <param name="reads">Stored observation and relationship lookups.</param>
/// <param name="lines">Authoritative private product baselines.</param>
/// <param name="reviews">Current review heads, independent of the saved approval references.</param>
/// <param name="proof">Existing comparison and reliance logic used by the tracker.</param>
/// <param name="bom">Existing released BOM scope and physical input reader.</param>
public sealed class ApplicabilityRecordedQueries(IApplicabilityReads reads, IProductLineReads lines, ICandidateReviewReads reviews,
    ProductLineQueries proof, NativeBomProjection bom)
{
    /// <summary>Qualify the bounded saved links for source and reference at one instant, without changing their history.</summary>
    internal async Task<(IReadOnlyList<ApplicabilityRecordedUse> Items, bool Truncated)> ReadAsync(ApplicabilityRow source,
        ApplicabilityReference reference, IReadOnlyList<ApplicabilityLink> uses, DateTimeOffset at, CancellationToken ct)
    {
        bool fromInput = reference.TrackerScope is not null;
        List<ApplicabilityRecordedUse> items = [];
        foreach (var use in uses.Take(ApplicabilityWire.MaxMatches))
        {
            ct.ThrowIfCancellationRequested();
            var link = use.Link;
            var target = fromInput ? await CounterpartAsync(link.Source, link.Location, ct)
                : await CounterpartAsync(use.Line.Source, use.Line.Location, ct);
            var targetRef = target is null ? null : ApplicabilityRules.Reference(target);
            var input = fromInput ? source : target;
            var scope = fromInput ? reference.TrackerScope : targetRef?.TrackerScope;
            var (state, reasons) = await UsabilityAsync(use, input, scope, at, ct);
            items.Add(new(link.Id, use.Line.Id, targetRef, scope, state, reasons, link.CreatedAt,
                link.Source.DocumentId, use.Line.Identity, link.Source.Assertions, fromInput ? link.Location : use.Line.Location)
            {
                DeclaredOriginCheck = target is null ? null : ApplicabilityRules.Suggest(source, target,
                    DateOnly.FromDateTime(at.UtcDateTime))?.Checks.SingleOrDefault(check =>
                        check.Field == CandidateFields.DeclaredOrigin && !check.Equal)
            });
        }
        return (items, uses.Count > ApplicabilityWire.MaxMatches);
    }

    /// <summary>Find a proof baseline only at source's own physical input in scope, with the original saved citations.</summary>
    internal async Task<Guid?> FindBaselineAsync(ApplicabilityRow source, ApplicabilityTrackerScope scope, CancellationToken ct)
    {
        if (ApplicabilityRules.Identity(source).Line is not { } key) return null;
        var candidates = await lines.ForBomAsync(scope.ProductKey, scope.BomReceiptId, [key], ct);
        List<Guid> matched = [];
        foreach (var baseline in candidates.Where(line => ProductScopeEvidence.Matches(line, source.Reference, scope)))
        {
            if (baseline.Source is not { } anchor || !await MatchSavedAsync(source, anchor, baseline.Location, ct)) continue;
            if (matched.Count > 0) return null;
            matched.Add(baseline.Id);
        }
        return matched is [var exact] ? exact : null;
    }

    /// <summary>Resolve the other side only when the saved citations identify exactly one current observed row.</summary>
    private async Task<ApplicabilityRow?> CounterpartAsync(ProductSourceRef? source, ProductSourceLocation? location,
        CancellationToken ct)
    {
        if (source is null || location is null) return null;
        var stored = await reads.SavedAssertionsAsync(source, ct);
        if (stored.Count != source.Assertions.Count) return null;
        var rows = await reads.PhysicalAsync(source.DocumentId, location, ApplicabilityWire.MaxMatches + 1, ct);
        if (rows.Count > ApplicabilityWire.MaxMatches) return null;
        return rows.Where(row => ApplicabilityProvenance.Matches(row, location, stored)).Take(2).ToArray() is [var exact] ? exact : null;
    }

    /// <summary>Match the original saved assertion payload, even when the currently approved value or version changed.</summary>
    private async Task<bool> MatchSavedAsync(ApplicabilityRow row, ProductSourceRef source, ProductSourceLocation? location,
        CancellationToken ct)
    {
        var stored = await reads.SavedAssertionsAsync(source, ct);
        return stored.Count == source.Assertions.Count && ApplicabilityProvenance.Matches(row, location, stored);
    }

    /// <summary>Separate explicit recorded use, active but restricted evidence and actual current tracker origin credit.</summary>
    private async Task<(string State, IReadOnlyList<string> Reasons)> UsabilityAsync(ApplicabilityLink use, ApplicabilityRow? input,
        ApplicabilityTrackerScope? scope, DateTimeOffset at, CancellationToken ct)
    {
        var reference = use.Link.Source;
        if (scope is null || input is null) return (ApplicabilityWire.Historical, [ApplicabilityWire.ScopeUnconfirmed]);
        var pins = reference.Assertions.Concat(use.Link.QualificationAssertions ?? []).ToArray();
        var heads = await reviews.GetLatestAsync(reference.DocumentId, pins.Select(item => item.AssertionId).ToArray(), ct);
        if (pins.Any(item => !heads.TryGetValue(item.AssertionId, out var head) ||
            !ProductProofRules.Approved(head) || head.Version != item.Version))
            return (ApplicabilityWire.Historical, [ApplicabilityWire.SourceVersionChanged]);

        TrackerSelection selection = new(scope.ProductKey, scope.Revision, scope.BomReceiptId, null);
        var origin = await bom.ProjectAsync(scope.ProductKey, scope.Revision, scope.BomReceiptId, null, ct);
        var matchingInputs = origin.Value?.Inputs.Where(item => item.LineId == use.Line.Identity.LineId).Take(2).ToArray();
        if (matchingInputs is not [var exact] || exact.Row != input.Reference.Locator.Row)
            return (ApplicabilityWire.Restricted, [ApplicabilityWire.ScopeUnconfirmed]);
        var candidates = await lines.ForBomAsync(scope.ProductKey, scope.BomReceiptId, [use.Line.Identity.LineId], ct);
        var matching = candidates.Where(line => TrackerOriginEvidence.Matches(selection, exact, line)).Take(2).ToArray();
        if (matching is not [var registered] || registered.Id != use.Line.Id ||
            !ProductScopeEvidence.Matches(registered, input.Reference, scope))
            return (ApplicabilityWire.Restricted, [ApplicabilityWire.ScopeUnconfirmed]);

        var detail = (await proof.AssembleAsync(use.Line.Id, ct, at)).Value;
        var storedLink = detail?.Links.SingleOrDefault(link => link.Id == use.Link.Id);
        if (detail is not { BaselineActive: true } || storedLink is not { Active: true } ||
            detail.Links.Any(link => link.RenewedFrom == use.Link.Id))
            return (ApplicabilityWire.Historical, [ApplicabilityWire.LinkInactive]);

        var used = TrackerOriginEvidence.Resolve(selection, detail);
        var eligible = detail.Comparisons.SelectMany(comparison => comparison.Sources)
            .Where(item => item.LinkId == use.Link.Id && item.EligibleForReliance).ToArray();
        if (used.Country is not null && used.Proofs.Any(proven => eligible.Any(item =>
            item.DocumentId == proven.DocumentId && item.AssertionId == proven.AssertionId && item.Version == proven.Version)))
            return (ApplicabilityWire.Usable, [ApplicabilityWire.CurrentTrackerProof]);
        var restrictions = detail.Comparisons.SelectMany(comparison => comparison.Sources)
            .Where(item => item.LinkId == use.Link.Id).Select(item => item.Restriction).OfType<string>()
            .Append(storedLink.Certificate?.Restriction).Append(used.Issue).OfType<string>()
            .Distinct(StringComparer.Ordinal).ToArray();
        return (ApplicabilityWire.Restricted, restrictions.Length == 0 ? [ApplicabilityWire.NotCurrentTrackerProof] : restrictions);
    }
}
