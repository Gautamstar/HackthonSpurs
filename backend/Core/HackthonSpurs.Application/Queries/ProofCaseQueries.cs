using System.Text;
using HackthonSpurs.Application.Commands;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Read an exact located proof case; observed literals and saved approvals stay independent.</summary>
public sealed class ProofCaseQueries(IApplicabilityReads observations, IDocumentReads documents,
    IProductLineReads lines, ProductReviewRows rows, NativeBomProjection bom, ProductLineQueries proof,
    IProofCaseAvailability availability, ProofCaseSettings settings, TimeProvider clock)
{
    /// <summary>Read the authenticated target and optional counterpart within a single repeatable snapshot.</summary>
    public Task<ReviewResult<ProofCaseView>> ExecuteAsync(ProofCaseSelector target, ProofCaseSelector? source, CancellationToken ct)
    {
        if (!Valid(target) || source is not null && !Valid(source))
            return Task.FromResult(new ReviewResult<ProofCaseView>(Error: Errors.InvalidProofCase));
        return lines.ReadSnapshotAsync(async token =>
        {
            var result = await AssembleAsync(target, source, clock.GetUtcNow(), token);
            return new ReviewResult<ProofCaseView>(result.Value?.View, result.Error);
        }, ct);
    }

    /// <summary>Verify the receipt, generation and UTF-8 row-key bounds of an exact selector.</summary>
    internal static bool Valid(ProofCaseSelector target) => target.DocumentId != Guid.Empty && target.ProjectionVersion > 0 &&
        !string.IsNullOrEmpty(target.RowKey) && Encoding.UTF8.GetByteCount(target.RowKey) <= ObservationDetail.MaxRowKeyBytes &&
        target.RowKey.Trim() == target.RowKey && !target.RowKey.Any(char.IsControl);

    /// <summary>Resolve current case operands in the caller's read or locked write transaction at asOf.</summary>
    internal async Task<ReviewResult<ProofCaseState>> AssembleAsync(ProofCaseSelector target, ProofCaseSelector? source,
        DateTimeOffset asOf, CancellationToken ct)
    {
        var input = await LoadAsync(target, ct);
        if (input.Value is not { } row) return new(Error: input.Error);
        ApplicabilityRow? counterpart = null;
        if (source is not null)
        {
            var candidate = await LoadAsync(source, ct);
            if (candidate.Value is not { } observed) return new(Error: candidate.Error);
            counterpart = observed;
        }
        var scoped = ApplicabilityRules.Reference(row);
        var keys = ApplicabilityRules.Identity(row);
        var baseline = await MatchAsync(row, scoped.TrackerScope, keys, ct);
        var targetReviews = await rows.LocatedAsync(row, ct);
        var sourceReviews = counterpart is null ? null : await rows.LocatedAsync(counterpart, ct);
        var line = baseline.Line;
        var detail = line is null ? null : (await proof.AssembleAsync(line.Id, ct, asOf)).Value;
        var enabled = settings.ScopedWritesEnabled && await availability.SwitchedAsync(ct);
        var result = ProofCasePresentation.Project(target, source, row, counterpart, targetReviews, sourceReviews,
            baseline.Kind, line, detail, enabled, asOf);
        if (line is not null)
        {
            var events = await availability.RecentAsync(line.Id, Policy.RecentProductDecisions + 1, ct);
            result = result with { Events = events.Take(Policy.RecentProductDecisions).ToArray(),
                EventsTruncated = events.Count > Policy.RecentProductDecisions };
        }
        return new(new(result, row, counterpart, targetReviews, sourceReviews, line));
    }

    /// <summary>Read only an immutable observation at the selected projection version, without starting work.</summary>
    private async Task<ReviewResult<ApplicabilityRow>> LoadAsync(ProofCaseSelector target, CancellationToken ct)
    {
        if (target.ProjectionVersion != ObservationQueue.Version) return new(Error: Errors.ObservationVersionChanged);
        var value = await observations.RowAsync(target.DocumentId, target.RowKey, ct);
        if (value is not null) return new(value);
        var status = await documents.GetStatusAsync(target.DocumentId, ct);
        return new(Error: status is null ? Errors.DocumentNotFound : status.Failed ? Errors.ProcessingFailed :
            await observations.ReadyAsync(target.DocumentId, ct) ? Errors.ObservationRowNotFound : Errors.ResultNotReady);
    }

    /// <summary>Match one authoritative baseline to the exact physical input and guard collisions even if it is stale.</summary>
    private async Task<(string Kind, ProductLine? Line)> MatchAsync(ApplicabilityRow row,
        ApplicabilityTrackerScope? scope, ApplicabilityIdentity keys, CancellationToken ct)
    {
        if (scope is null || keys.Line is null || keys.Part is null || row.ScopeKey is null ||
            new[] { scope.ProductKey, scope.Revision, row.ScopeKey }.Any(key =>
                Encoding.UTF8.GetByteCount(key) > ObservationDetail.MaxRowKeyBytes)) return (ProofCaseWire.Unsupported, null);
        var release = await bom.ProjectAsync(scope.ProductKey, scope.Revision, scope.BomReceiptId, null, ct);
        var matches = release.Value?.Inputs.Where(input => input.LineId == keys.Line).Take(2).ToArray();
        if (matches is null or []) return (ProofCaseWire.Unsupported, null);
        if (matches is not [var exact] || exact.Row != row.Reference.Locator.Row || exact.Source.Sheet != row.Reference.Locator.Sheet ||
            exact.PartId != keys.Part || exact.LotId != keys.Lot || exact.SupplierId != keys.Supplier)
            return (ProofCaseWire.Ambiguous, null);

        var existing = await lines.ForBomAsync(scope.ProductKey, scope.BomReceiptId, [keys.Line], ct);
        var matchesLine = existing.Where(line => line.Location is { } location &&
            location.Sheet == exact.Source.Sheet && location.Row == exact.Row &&
            location.HeaderRow == exact.HeaderRow && location.FirstColumn == exact.Block).Take(2).ToArray();
        if (matchesLine is []) return (ProofCaseWire.Missing, null);
        if (matchesLine is not [var one]) return (ProofCaseWire.Ambiguous, null);
        var selected = new TrackerSelection(scope.ProductKey, scope.Revision, scope.BomReceiptId, null);
        if (!TrackerOriginEvidence.Matches(selected, exact, one) ||
            !ProductScopeEvidence.Matches(one, row.Reference, scope))
            return (ProofCaseWire.Ambiguous, null);
        return (one.Scope is null ? ProofCaseWire.Legacy : ProofCaseWire.Scoped, one);
    }
}
