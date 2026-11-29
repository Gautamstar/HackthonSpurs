using System.Text;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Read relationships of one exact projected row in a consistent private snapshot.</summary>
/// <param name="reads">Projection and relation read port.</param>
/// <param name="documents">Existing immutable receipt reader.</param>
/// <param name="lines">Existing private tracker snapshot boundary.</param>
/// <param name="recorded">Classifier for prior authorized associations.</param>
/// <param name="clock">UTC clock shared with product proof.</param>
public sealed class ApplicabilityQueries(IApplicabilityReads reads, IDocumentReads documents, IProductLineReads lines,
    ApplicabilityRecordedQueries recorded, TimeProvider clock)
{
    /// <summary>Find recorded use and suggested matches of rowKey within receiptId; never create or mutate either.</summary>
    public Task<ReviewResult<ApplicabilityView>> ExecuteAsync(Guid receiptId, string rowKey, int projectionVersion, CancellationToken ct)
    {
        if (receiptId == Guid.Empty || rowKey.Length == 0 || Encoding.UTF8.GetByteCount(rowKey) > ObservationDetail.MaxRowKeyBytes ||
            rowKey.Any(char.IsControl) || rowKey.Trim() != rowKey || projectionVersion < 1)
            return Task.FromResult(new ReviewResult<ApplicabilityView>(Error: Errors.InvalidObservationQuery));
        if (projectionVersion != ObservationQueue.Version)
            return Task.FromResult(new ReviewResult<ApplicabilityView>(Error: Errors.ObservationVersionChanged));
        return lines.ReadSnapshotAsync(token => BuildAsync(receiptId, rowKey, token), ct);
    }

    /// <summary>Build the view with one date and bounded searches over a stable read snapshot.</summary>
    private async Task<ReviewResult<ApplicabilityView>> BuildAsync(Guid receiptId, string rowKey, CancellationToken ct)
    {
        var row = await reads.RowAsync(receiptId, rowKey, ct);
        if (row is null)
        {
            var status = await documents.GetStatusAsync(receiptId, ct);
            var error = status is null ? Errors.DocumentNotFound : status.Failed ? Errors.ProcessingFailed :
                await reads.ReadyAsync(receiptId, ct) ? Errors.ObservationRowNotFound : Errors.ResultNotReady;
            return new(Error: error);
        }
        var reference = ApplicabilityRules.Reference(row);
        var at = clock.GetUtcNow();
        DateOnly today = DateOnly.FromDateTime(at.UtcDateTime);
        var keys = ApplicabilityRules.Identity(row);
        var opposingKind = reference.Kind switch
        {
            ObservationWire.Material => ObservationWire.Declaration,
            ObservationWire.Declaration => ObservationWire.Material,
            _ => null
        };
        bool find = opposingKind is not null && ApplicabilityRules.CanLookUp(keys);
        var baseline = reference.TrackerScope is { } scope ? await recorded.FindBaselineAsync(row, scope, ct) : null;
        bool reverse = reference.Kind is ObservationWire.Declaration or ObservationWire.SourceRow;
        var window = await reads.WindowAsync(keys, reference, find ? opposingKind : null, baseline, reverse,
            ApplicabilityWire.MaxMatches + 1, ct);
        var uses = await recorded.ReadAsync(row, reference, window.Links, at, ct);
        var evaluated = window.Candidates.Select(target => ApplicabilityRules.Suggest(row, target, today))
            .OfType<ApplicabilitySuggestion>().ToArray();
        bool capped = evaluated.Length > ApplicabilityWire.MaxMatches;
        var proposals = evaluated.Take(ApplicabilityWire.MaxMatches).ToArray();
        bool truncated = uses.Truncated || capped;
        var lookup = opposingKind is null ? ApplicabilityWire.LookupUnsupported : !find ? ApplicabilityWire.LookupInsufficient
            : capped ? ApplicabilityWire.LookupLimited : ApplicabilityWire.LookupSearched;
        bool ambiguous = capped || proposals.Count(item => item.State == ApplicabilityWire.Candidate) > 1;
        if (ambiguous)
            proposals = proposals.Select(item => item.State != ApplicabilityWire.Candidate ? item : item with
            {
                State = ApplicabilityWire.Ambiguous,
                Reasons = item.Reasons.Append(ApplicabilityWire.MatchNotUnique).ToArray()
            }).ToArray();
        return new(new(reference, today, lookup, uses.Items, proposals, truncated));
    }
}
