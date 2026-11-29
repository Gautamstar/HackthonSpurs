using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Commands;

/// <summary>Append explicitly justified administrative reliance without changing the source, baseline or eligibility facts.</summary>
/// <param name="reads">Private authorized baselines and associated receipts.</param>
/// <param name="queries">Build comparisons from the latest locked source revisions.</param>
/// <param name="writer">Atomic reliance persistence and replay lookup.</param>
/// <param name="clock">The server timestamp for the authorization event.</param>
public sealed class SaveProductReliance(IProductLineReads reads, ProductLineQueries queries,
    IProductLineWriter writer, TimeProvider clock)
{
    /// <summary>Record input against id as actor only when the observed comparison and history versions still match.</summary>
    public Task<ReviewResult<ProductRelianceDecision>> ExecuteAsync(Guid id, ProductRelianceInput input, Guid actor, CancellationToken ct) =>
        !ProductLineInputRules.Reliance(input, actor) ? Task.FromResult(new ReviewResult<ProductRelianceDecision>(Error: Errors.InvalidProductRequest))
            : writer.InTransactionAsync(token => SaveAsync(id, input, actor, token), ct);

    /// <summary>Serialize competing decisions for id and freeze the latest review operands under receipt locks.</summary>
    private async Task<ReviewResult<ProductRelianceDecision>> SaveAsync(Guid id, ProductRelianceInput input, Guid actor, CancellationToken ct)
    {
        if (!await writer.LockLineAsync(id, ct)) return new(Error: Errors.ProductLineNotFound);
        var fingerprint = ProductProofDigest.Of(new { actor, input });
        var replay = await writer.FindDecisionAsync(id, input.OperationId, ct);
        if (replay is not null)
            return replay.Fingerprint == fingerprint ? new(replay.Value) : new(Error: Errors.ProductOperationConflict);

        var line = (await reads.GetAsync(id, ct))!;
        var links = await reads.LinksAsync(id, ct);
        await writer.LockReceiptsAsync(links.Select(link => link.Source.DocumentId)
            .Concat(line.Source is { } baseline ? [baseline.DocumentId] : Array.Empty<Guid>()), ct);
        if (links.Any(link => link.UniquePartHsOnly)) await writer.LockPartAsync(line.Identity.PartId, ct);
        var now = clock.GetUtcNow();
        var result = await queries.AssembleAsync(id, ct, now);
        if (result.Value is not { } detail) return new(Error: result.Error);
        var comparison = detail.Comparisons.Single(item => item.Field == input.Field);
        var version = comparison.History.LastOrDefault()?.Version ?? 0;
        if (input.Revision != comparison.Revision || input.ExpectedVersion != version)
            return new(Error: Errors.ProductVersionConflict);
        if (!Available(comparison, input))
            return new(Error: Errors.ProductRelianceUnavailable);

        var decision = new ProductRelianceDecision(version + 1, input.OperationId, input.Field, input.Revision,
            input.Action, input.Reason, input.AssertionId, actor, now, comparison.Baseline, comparison.Sources,
            comparison.BaselineEligibleForReliance, comparison.BaselineRestriction);
        await writer.AppendDecisionAsync(id, decision, fingerprint, ct);
        return new(decision);
    }

    /// <summary>Check that the intended target still has eligible proof on this exact basis.</summary>
    private static bool Available(ProductComparison comparison, ProductRelianceInput input) => input.Action switch
    {
        ProductWire.RelyOnSource => comparison.Sources.Any(item => item.AssertionId == input.AssertionId && item.EligibleForReliance),
        ProductWire.KeepBaseline => comparison.BaselineEligibleForReliance,
        _ => input.Action == ProductWire.Unresolved
    };
}
