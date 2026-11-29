using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Commands;

/// <summary>Establish one scoped baseline from approved identity or explicitly bind its exact legacy predecessor.</summary>
public sealed class ProofCaseEstablishment(IProductLineWriter product, IProofCaseWriter writer)
{
    /// <summary>Confirm every required row identity under the caller's locks and record only the intended baseline action.</summary>
    internal async Task<ReviewResult<ProofCaseEvent>> ExecuteAsync(ProofCaseState state, ProofCaseActionInput input,
        Guid actor, DateTimeOffset asOf, string fingerprint, CancellationToken ct)
    {
        var target = state.View.Target;
        if (state.TargetReviews is not { } row || ProductProofRules.WorkbookIdentity(row) is not { } identity ||
            !ProofCasePresentation.IdentityMatches(target, identity) ||
            ApplicabilityRules.Reference(state.Target).TrackerScope is not { } scope)
            return new(Error: Errors.ProductSourceUnconfirmed);
        var selected = new ProductSourceRef(target.DocumentId, input.Assertions!);
        var approved = row.Claims.Select(ProductProofRules.Value).OfType<ProductValue>()
            .Select(value => new ProductAssertionRef(value.AssertionId!, value.Version!.Value)).ToHashSet();
        if (!selected.Assertions.All(approved.Contains) || !ProductProofRules.CoversIdentity(identity, row, selected, workbook: true))
            return new(Error: Errors.ProductVersionConflict);
        if (state.Line?.Id != input.LegacyLineId || state.Line?.Scope is not null)
            return new(Error: Errors.ProofCaseUnavailable);

        await product.LockPartAsync(identity.PartId, ct);
        var id = await writer.EnsureScopeAsync(state.Target, scope, ct);
        if (id is not { } scopeId) return new(Error: Errors.ProofCaseChanged);
        if (state.Line is { } legacy)
        {
            if (legacy.Source is null || state.View.Proof is not { BaselineActive: true } ||
                !legacy.Source.Assertions.All(approved.Contains) ||
                !ProductProofRules.CoversIdentity(identity, row, legacy.Source, workbook: true))
                return new(Error: Errors.ProductSourceUnconfirmed);
            return await writer.BindLegacyAsync(legacy.Id, scopeId, target.RowKey, ct)
                ? new(new(input.Action, input.OperationId, Guid.NewGuid(), legacy.Id)) : new(Error: Errors.ProductLineExists);
        }

        var line = new ProductLine(Guid.NewGuid(), identity, ProductWire.Workbook, ProductLineQueries.BaselineValues(row),
            ProductProofRules.WithIdentityEvidence(selected, row), input.OperationId, input.Reason, actor, asOf, row.Location);
        return await writer.InsertScopedAsync(line, scopeId, target.RowKey, fingerprint, ct)
            ? new(new(input.Action, input.OperationId, line.Id, line.Id)) : new(Error: Errors.ProductLineExists);
    }
}
