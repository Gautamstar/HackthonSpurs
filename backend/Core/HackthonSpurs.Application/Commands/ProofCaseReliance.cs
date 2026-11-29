using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Commands;

/// <summary>Append only the selected decision about a current exact comparison, with a distinct authorization intent.</summary>
public sealed class ProofCaseReliance(IProductLineWriter writer, ProductReviewRows rows)
{
    /// <summary>Fence comparison and history at asOf, pin the chosen link, and preserve all existing decision operands.</summary>
    internal async Task<ReviewResult<ProofCaseEvent>> ExecuteAsync(ProofCaseState state, ProofCaseActionInput input,
        Guid actor, DateTimeOffset asOf, string fingerprint, CancellationToken ct)
    {
        if (state.Line is not { Scope: not null } line || state.View.Proof is not { BaselineActive: true } proof)
            return new(Error: Errors.ProofCaseUnavailable);
        var comparison = proof.Comparisons.Single(item => item.Field == input.Field);
        int version = comparison.History.LastOrDefault()?.Version ?? 0;
        if (input.ExpectedVersion != version || input.Revision != comparison.Revision)
            return new(Error: Errors.ProductVersionConflict);
        if (!await AvailableAsync(state, proof, comparison, input, ct)) return new(Error: Errors.ProductRelianceUnavailable);

        var decision = new ProductRelianceDecision(version + 1, input.OperationId, input.Field!, input.Revision!,
            input.Decision!, input.Reason, input.AssertionId, actor, asOf, comparison.Baseline, comparison.Sources,
            comparison.BaselineEligibleForReliance, comparison.BaselineRestriction, input.LinkId);
        await writer.AppendDecisionAsync(line.Id, decision, fingerprint, ct);
        return new(new(input.Action, input.OperationId, input.OperationId, line.Id));
    }

    /// <summary>Reuse baseline policy and require current independently authorized proof for the explicitly chosen source.</summary>
    private async Task<bool> AvailableAsync(ProofCaseState state, ProductLineDetail proof, ProductComparison comparison,
        ProofCaseActionInput input, CancellationToken ct)
    {
        if (input.Decision == ProductWire.Unresolved) return true;
        if (input.Decision == ProductWire.KeepBaseline) return comparison.BaselineEligibleForReliance;
        var candidates = comparison.Sources.Where(item => item.AssertionId == input.AssertionId && item.LinkId == input.LinkId &&
            item.EligibleForReliance && (state.Source is null || item.DocumentId == state.Source.Reference.DocumentId &&
                state.SourceReviews is { } chosen && proof.Links.Any(link => link.Id == input.LinkId && link.Location == chosen.Location)))
            .Take(2).ToArray();
        if (candidates is not [var source] || proof.Links.SingleOrDefault(link => link.Id == source.LinkId) is not { } authorized ||
            !authorized.Source.Assertions.Contains(new(source.AssertionId, source.Version)) ||
            (await rows.GetAsync(authorized.Source, true, ct)).Value is not { } current ||
            !ProofCasePresentation.PinsCurrent(authorized, current)) return false;
        return comparison.Field == CandidateFields.SuggestedHs || proof.TrackerOriginAuthorizations.Any(item =>
            item.LinkId == source.LinkId && item.AssertionId == source.AssertionId && item.Version == source.Version && item.Eligible);
    }
}
