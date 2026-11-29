using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Commands;

/// <summary>Execute one explicitly authorized case action and atomically persist its replay receipt.</summary>
public sealed class SaveProofCaseAction(ProofCaseQueries cases, ProofCaseEstablishment establish, ProofCaseSourceActions sourceActions,
    ProofCaseReliance rely, IProductLineReads reads, IProductLineWriter product, IProofCaseWriter writer,
    IProofCaseAvailability availability, ProofCaseSettings settings, TimeProvider clock)
{
    /// <summary>Validate input for the exact target and optional source, then serialize under actor's transaction.</summary>
    public Task<ReviewResult<ProofCaseEvent>> ExecuteAsync(ProofCaseSelector target, ProofCaseSelector? source,
        ProofCaseActionInput input, Guid actor, CancellationToken ct) =>
        !settings.ScopedWritesEnabled ? Task.FromResult(new ReviewResult<ProofCaseEvent>(Error: Errors.ProofCaseDisabled)) :
        !ProofCaseActionRules.Valid(target, source, input, actor)
            ? Task.FromResult(new ReviewResult<ProofCaseEvent>(Error: Errors.InvalidProofCase))
            : product.InTransactionAsync(token => SaveAsync(target, source, input, actor, token), ct);

    /// <summary>Fence one operation, then lock line and receipts before reevaluating all targets and versions.</summary>
    private async Task<ReviewResult<ProofCaseEvent>> SaveAsync(ProofCaseSelector target, ProofCaseSelector? source,
        ProofCaseActionInput input, Guid actor, CancellationToken ct)
    {
        if (!await availability.SwitchedAsync(ct)) return new(Error: Errors.ProofCaseDisabled);
        var fingerprint = ProductProofDigest.Of(new { shape = 1, actor, target, source, input });
        await writer.LockOperationAsync(input.OperationId, ct);
        var prior = await writer.FindAsync(input.OperationId, ct);
        if (prior is not null) return prior.Fingerprint == fingerprint ? new(prior.Value) : new(Error: Errors.ProductOperationConflict);

        var now = clock.GetUtcNow();
        var discovered = await cases.AssembleAsync(target, source, now, ct);
        if (discovered.Value is not { } initial) return new(Error: discovered.Error);
        var receiptIds = source is null ? new List<Guid> { target.DocumentId } : [target.DocumentId, source.DocumentId];
        if (initial.Line is { } line)
        {
            if (!await writer.LockTargetAsync(line.Id, ct)) return new(Error: Errors.ProofCaseChanged);
            var associations = await reads.LinksAsync(line.Id, ct);
            receiptIds.AddRange(associations.Select(item => item.Source.DocumentId));
            // Part uniqueness is shared with the old HS-only gate; preserve lock order line, receipts, then part.
            await product.LockReceiptsAsync(receiptIds, ct);
            if (associations.Any(item => item.UniquePartHsOnly)) await product.LockPartAsync(line.Identity.PartId, ct);
        }
        else await product.LockReceiptsAsync(receiptIds, ct);

        var verified = await cases.AssembleAsync(target, source, now, ct);
        if (verified.Value is not { } state) return new(Error: verified.Error);
        if (initial.Line?.Id != state.Line?.Id || state.View.CaseId != input.CaseId || state.View.ExpectedDigest != input.ExpectedDigest)
            return new(Error: Errors.ProofCaseChanged);
        if (!state.View.AvailableActions.Contains(input.Action)) return new(Error: Errors.ProofCaseUnavailable);

        var result = input.Action switch
        {
            ProofCaseWire.Establish => await establish.ExecuteAsync(state, input, actor, now, fingerprint, ct),
            ProofCaseWire.Link or ProofCaseWire.Renew => await sourceActions.ExecuteAsync(state, input, actor, now, fingerprint, ct),
            ProofCaseWire.Rely => await rely.ExecuteAsync(state, input, actor, now, fingerprint, ct),
            _ => new ReviewResult<ProofCaseEvent>(Error: Errors.InvalidProofCase)
        };
        if (result.Value is { } saved) await writer.JournalAsync(saved, actor, input.Reason, fingerprint, ct);
        return result;
    }
}
