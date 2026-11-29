using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Project selected native receipts and current private reviewed proof in the same read-only snapshot.</summary>
/// <param name="native">Scope and cited value projection from immutable published workbook cells.</param>
/// <param name="lines">Product ledger queries and snapshot boundary.</param>
/// <param name="products">Current product proof qualification and decisions.</param>
/// <param name="clock">One request timestamp for all origin validity checks.</param>
/// <param name="observations">Batched read of exact immutable navigation addresses, not proof.</param>
public sealed class PrivateValueTrackerQueries(NativeBomProjection native, IProductLineReads lines,
    ProductLineQueries products, TimeProvider clock, ITrackerObservationReads observations)
{
    /// <summary>Discover observed product and revision choices for the explicitly selected BOM receipt.</summary>
    public async Task<ReviewResult<TrackerScopes>> ScopesAsync(Guid bomReceiptId, CancellationToken ct)
    {
        var projected = await native.DiscoverAsync(bomReceiptId, ct);
        return projected.Value is { } scopes ? new(new(scopes)) : new(Error: projected.Error);
    }

    /// <summary>Read the exact receipt selection, applying current proof and homogeneous material coverage.</summary>
    public Task<ReviewResult<PrivateValueTracker>> ReadAsync(TrackerSelection selection, CancellationToken ct) =>
        lines.ReadSnapshotAsync(token => ProjectAsync(selection, clock.GetUtcNow(), token), ct);

    /// <summary>Assemble the selected native inputs with their currently attributable evidence and gaps.</summary>
    private async Task<ReviewResult<PrivateValueTracker>> ProjectAsync(TrackerSelection selection, DateTimeOffset asOf,
        CancellationToken ct)
    {
        var projection = await native.ProjectAsync(selection.ProductKey, selection.Revision, selection.BomReceiptId,
            selection.CostingReceiptId, ct);
        if (projection.Value is not { } source) return new(Error: projection.Error);

        var addresses = (source.ObservationBatch is { } batch ? await observations.MatchAsync(batch, ct) : [])
            .ToLookup(item => item.Row);
        var printed = source.Inputs.Where(row => row.LineId is not null)
            .ToLookup(row => row.LineId!, StringComparer.Ordinal);
        var baselines = (await lines.ForBomAsync(selection.ProductKey, selection.BomReceiptId,
            printed.Select(group => group.Key).ToArray(), ct)).ToLookup(line => line.Identity.LineId, StringComparer.Ordinal);
        List<TrackerInput> inputs = [];
        foreach (var row in source.Inputs)
        {
            ct.ThrowIfCancellationRequested();
            ProductLineDetail? detail = null;
            bool ambiguous = false;
            if (row.LineId is { } lineId)
            {
                var exact = baselines[lineId].Where(line => TrackerOriginEvidence.Matches(selection, row, line)).Take(2).ToArray();
                ambiguous = printed[lineId].Skip(1).Any() || exact.Length > 1;
                if (!ambiguous && exact is [var baseline])
                    detail = (await products.AssembleAsync(baseline.Id, ct, asOf)).Value;
            }
            var origin = ambiguous ? new TrackerOrigin(TrackerWire.Unknown, null, ValueTrackerWire.BomScopeUnconfirmed, [])
                : TrackerOriginEvidence.Resolve(selection, detail);
            var (address, addressIssue) = Navigation(addresses[row.Row]);
            inputs.Add(new(row.LineId, row.PartId, row.Description, row.Quantity, row.Unit, row.LotId, row.SupplierId,
                row.Supplier, row.UnitCost, row.ExtendedCost, row.Source, detail?.Line.Id, origin.Status,
                origin.Country, origin.Issue, origin.Proofs, row.SuggestedHs, address, addressIssue));
        }

        var coverage = TrackerMaterialCoverage.Calculate(inputs, source.BomInputsComplete);
        var issues = coverage.Issue is { } issue ? source.Issues.Append(issue).ToArray() : source.Issues;
        return new(new(selection.ProductKey, selection.Revision, selection.BomReceiptId, selection.CostingReceiptId,
            source.BomRevision, source.FinishedUnitCost, source.CostCompatibility, coverage.Currency,
            coverage.DenominatorComplete, coverage.TotalValue, coverage.KnownValue, coverage.RegionalValue,
            coverage.NonRegionalValue, coverage.UnknownOriginValue, coverage.EvidenceCoveragePercent, coverage.RegionalEvidencePercent,
            coverage.CostedLineCount, coverage.MissingCostLineCount, inputs, issues,
            DateOnly.FromDateTime(asOf.UtcDateTime), source.CostBasisDate, TrackerMaterialCoverage.PriorityIndex(inputs, coverage)));
    }

    /// <summary>Accept a single verified pointer for the same native row, or expose its bounded failure reason.</summary>
    private static (TrackerObservationPointer? Address, string? Issue) Navigation(IEnumerable<TrackerObservationMatch> matches) =>
        matches.Take(2).ToArray() switch
        {
            [{ Observation: { } address, Issue: null }] => (address, null),
            [_, _] or [{ Issue: ValueTrackerWire.ObservationAmbiguous }] => (null, ValueTrackerWire.ObservationAmbiguous),
            _ => (null, ValueTrackerWire.ObservationUnavailable)
        };
}
