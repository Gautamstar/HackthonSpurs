using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Commands;

/// <summary>Bind a physically identified, human-reviewed source row to an existing private BOM line.</summary>
/// <param name="reads">Private baseline, associations and receipt digests.</param>
/// <param name="rows">Current source evidence and versioned candidate reviews.</param>
/// <param name="queries">Consistent line projection used after successful association.</param>
/// <param name="writer">Atomic association persistence.</param>
/// <param name="clock">The server timestamp for the authorization event.</param>
public sealed class LinkProductSource(IProductLineReads reads, ProductReviewRows rows, ProductLineQueries queries,
    IProductLineWriter writer, TimeProvider clock)
{
    /// <summary>Record input against id as the authenticated actor and return the line's current view.</summary>
    public Task<ReviewResult<ProductLineDetail>> ExecuteAsync(Guid id, ProductLinkInput input, Guid actor, CancellationToken ct) =>
        !ProductLineInputRules.Envelope(input.OperationId, actor, input.Reason) || !ProductLineInputRules.Reference(input.Source)
            ? Task.FromResult(new ReviewResult<ProductLineDetail>(Error: Errors.InvalidProductRequest))
            : writer.InTransactionAsync(token => LinkAsync(id, input, actor, token), ct);

    /// <summary>Serialize competing associations for id and confirm the reviewed row under receipt locks.</summary>
    private async Task<ReviewResult<ProductLineDetail>> LinkAsync(Guid id, ProductLinkInput input, Guid actor, CancellationToken ct)
    {
        if (!await writer.LockLineAsync(id, ct)) return new(Error: Errors.ProductLineNotFound);
        var fingerprint = ProductProofDigest.Of(new { actor, input });
        var replay = await writer.FindLinkAsync(id, input.OperationId, ct);
        if (replay is not null && replay.Fingerprint != fingerprint) return new(Error: Errors.ProductOperationConflict);
        var line = (await reads.GetAsync(id, ct))!;
        var links = await reads.LinksAsync(id, ct);
        await writer.LockReceiptsAsync(links.Select(link => link.Source.DocumentId).Append(input.Source.DocumentId)
            .Concat(line.Source is { } baseline ? [baseline.DocumentId] : Array.Empty<Guid>()), ct);
        if (replay is not null) return await queries.AssembleAsync(id, ct);
        if (links.Count >= Policy.MaxProductLinks) return new(Error: Errors.ProductLinkLimit);

        ProductReviewedRow? origin = null;
        if (line.Source is { } reference)
        {
            origin = (await rows.GetAsync(reference, false, ct)).Value;
            if (origin is null || origin.Location != line.Location || ProductProofRules.WorkbookIdentity(origin) != line.Identity)
                return new(Error: Errors.ProductSourceUnconfirmed);
        }
        var lookup = await rows.GetAsync(input.Source, true, ct);
        if (lookup.Value is not { } row) return new(Error: lookup.Error);
        if (input.UniquePartHsOnly) await writer.LockPartAsync(line.Identity.PartId, ct);
        bool matches = input.ReviewedBlanketSupplier
            ? !input.UniquePartHsOnly && BlanketSupplierLink.Allows(line, origin, row, input.Source, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))
            : input.UniquePartHsOnly
            ? PartOnlyClassification.Allows(line.Identity, row, input.Source) && await reads.UniquePartAsync(line.Identity.PartId, ct)
            : ProductProofRules.Links(line.Identity, row) && ProductProofRules.CoversIdentity(line.Identity, row, input.Source, workbook: false);
        if (!matches)
            return new(Error: Errors.ProductSourceUnconfirmed);
        var hash = await reads.ReceiptHashAsync(input.Source.DocumentId, ct);
        if (hash is null) return new(Error: Errors.DocumentNotFound);
        if (line.Source is { } own && hash == await reads.ReceiptHashAsync(own.DocumentId, ct))
            return new(Error: Errors.ProductLinkConflict);

        var link = new ProductLink(Guid.NewGuid(), input.OperationId, input.Reason, actor, clock.GetUtcNow(),
            ProductProofRules.WithIdentityEvidence(input.Source, row), Location: row.Location, UniquePartHsOnly: input.UniquePartHsOnly,
            ReviewedBlanketSupplier: input.ReviewedBlanketSupplier);
        if (!await writer.InsertLinkAsync(id, link, hash, ProductProofDigest.Of(row.Location), fingerprint, ct))
            return new(Error: Errors.ProductLinkConflict);
        return await queries.AssembleAsync(id, ct);
    }
}
