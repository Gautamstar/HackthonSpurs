using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Commands;

/// <summary>Record one explicit administrative baseline, or use only the approved values of one native workbook row.</summary>
/// <param name="rows">Current independent review sources and versions.</param>
/// <param name="writer">Atomic baseline persistence.</param>
/// <param name="clock">The server timestamp for the authorization event.</param>
public sealed class CreateProductLine(ProductReviewRows rows, IProductLineWriter writer, TimeProvider clock)
{
    /// <summary>Create the baseline using input from the authenticated actor, with exact operation replay.</summary>
    public Task<ReviewResult<ProductLine>> ExecuteAsync(ProductCreateInput input, Guid actor, CancellationToken ct)
    {
        if (!ProductLineInputRules.Envelope(input.OperationId, actor, input.Reason) ||
            (input.Source is not null && (!ProductLineInputRules.Reference(input.Source) || input.Identity is not null || input.Values is not null)) ||
            (input.Source is null && input.Identity is null))
            return Task.FromResult(new ReviewResult<ProductLine>(Error: Errors.InvalidProductRequest));
        return writer.InTransactionAsync(token => CreateAsync(input, actor, token), ct);
    }

    /// <summary>Recheck replay and atomically create input from a manual specification or a locked native receipt.</summary>
    private async Task<ReviewResult<ProductLine>> CreateAsync(ProductCreateInput input, Guid actor, CancellationToken ct)
    {
        var fingerprint = ProductProofDigest.Of(new { actor, input });
        var replay = await writer.FindCreateAsync(input.OperationId, ct);
        if (replay is not null) return Replay(replay, fingerprint);

        ProductIdentity? identity;
        IReadOnlyList<ProductValue>? values;
        ProductSourceRef? source = null;
        ProductSourceLocation? location = null;
        if (input.Source is { } reference)
        {
            await writer.LockReceiptsAsync([reference.DocumentId], ct);
            replay = await writer.FindCreateAsync(input.OperationId, ct);
            if (replay is not null) return Replay(replay, fingerprint);
            var lookup = await rows.GetAsync(reference, true, ct);
            if (lookup.Value is not { Location.Sheet: not null } row) return new(Error: lookup.Error ?? Errors.ProductSourceUnconfirmed);
            identity = ProductProofRules.WorkbookIdentity(row);
            if (identity is null || !ProductProofRules.CoversIdentity(identity, row, reference, workbook: true))
                return new(Error: Errors.ProductSourceUnconfirmed);
            values = ProductLineQueries.BaselineValues(row);
            source = ProductProofRules.WithIdentityEvidence(reference, row);
            location = row.Location;
        }
        else
        {
            identity = ProductLineInputRules.Identity(input.Identity!);
            values = ProductLineInputRules.ManualValues(input.Values);
            if (identity is null || values is null) return new(Error: Errors.InvalidProductRequest);
        }

        var line = new ProductLine(Guid.NewGuid(), identity, source is null ? ProductWire.Manual : ProductWire.Workbook,
            values, source, input.OperationId, input.Reason, actor, clock.GetUtcNow(), location);
        await writer.LockPartAsync(identity.PartId, ct);
        if (await writer.InsertLineAsync(line, fingerprint, ct)) return new(line);
        replay = await writer.FindCreateAsync(input.OperationId, ct);
        return replay is not null ? Replay(replay, fingerprint) : new(Error: Errors.ProductLineExists);
    }

    /// <summary>Use the historical row only when its original request fingerprint and actor match.</summary>
    private static ReviewResult<ProductLine> Replay(ProductStored<ProductLine> replay, string fingerprint) =>
        replay.Fingerprint == fingerprint ? new(replay.Value) : new(Error: Errors.ProductOperationConflict);
}
