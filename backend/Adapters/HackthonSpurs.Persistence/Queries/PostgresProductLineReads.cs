using System.Data;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.EntityFrameworkCore;

namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Read private product snapshots and review history without changing the independent ledgers.</summary>
/// <param name="db">Request-scoped document database and transaction.</param>
public sealed class PostgresProductLineReads(DocumentsDb db) : IProductLineReads
{
    /// <inheritdoc />
    public async Task<bool> UniquePartAsync(string partId, CancellationToken ct) =>
        (await db.Database.SqlQueryRaw<Guid>("""
            SELECT id FROM private_product_lines WHERE lower(payload->'identity'->>'partId') = lower({0}) LIMIT 2
            """, partId).ToArrayAsync(ct)).Length == 1;

    /// <inheritdoc />
    public async Task<T> ReadSnapshotAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var result = await read(ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductLine>> ListAsync(int offset, int limit, CancellationToken ct)
    {
        var rows = await db.Database.SqlQueryRaw<string>("""
            SELECT payload::text AS "Value" FROM private_product_lines
            ORDER BY product_key, line_key OFFSET {0} LIMIT {1}
            """, offset, limit).ToArrayAsync(ct);
        return rows.Select(ProductProofJson.Read<ProductLine>).ToArray();
    }

    /// <inheritdoc />
    public async Task<ProductLine?> GetAsync(Guid id, CancellationToken ct)
    {
        var rows = await db.Database.SqlQueryRaw<string>(
            "SELECT payload::text AS \"Value\" FROM private_product_lines WHERE id = {0}", id).ToArrayAsync(ct);
        return rows.Length == 0 ? null : ProductProofJson.Read<ProductLine>(rows[0]);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductLine>> ForBomAsync(string productKey, Guid bomReceiptId,
        IReadOnlyList<string> lineIds, CancellationToken ct)
    {
        if (lineIds.Count == 0) return [];
        var rows = await db.Database.SqlQueryRaw<string>("""
            SELECT payload::text AS "Value" FROM private_product_lines
            WHERE product_key = {0} AND source_document_id = {1} AND line_key = ANY({2}::text[])
            """, productKey, bomReceiptId, lineIds.ToArray()).ToArrayAsync(ct);
        return rows.Select(ProductProofJson.Read<ProductLine>).ToArray();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductLink>> LinksAsync(Guid id, CancellationToken ct)
    {
        var rows = await db.Database.SqlQueryRaw<string>("""
            SELECT payload::text AS "Value" FROM private_product_links WHERE line_id = {0} ORDER BY id
            """, id).ToArrayAsync(ct);
        return rows.Select(ProductProofJson.Read<ProductLink>).ToArray();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductRelianceDecision>> DecisionsAsync(Guid id, CancellationToken ct)
    {
        string[] fields = [CandidateFields.SuggestedHs, CandidateFields.ManufacturingOrigin, CandidateFields.DeclaredOrigin];
        var rows = await db.Database.SqlQueryRaw<string>("""
            SELECT recent.payload::text AS "Value"
            FROM unnest({0}::text[]) AS kind(field)
            CROSS JOIN LATERAL (
                SELECT payload FROM private_product_reliance
                WHERE line_id = {1} AND field = kind.field
                ORDER BY version DESC LIMIT {2}
            ) AS recent
            """, fields, id, Policy.RecentProductDecisions).ToArrayAsync(ct);
        return rows.Select(ProductProofJson.Read<ProductRelianceDecision>).ToArray();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProductRelianceDecision>> HistoryAsync(Guid id, string field, int after, int limit, CancellationToken ct)
    {
        var rows = await db.Database.SqlQueryRaw<string>("""
            SELECT payload::text AS "Value" FROM private_product_reliance
            WHERE line_id = {0} AND field = {1} AND version > {2}
            ORDER BY version LIMIT {3}
            """, id, field, after, limit).ToArrayAsync(ct);
        return rows.Select(ProductProofJson.Read<ProductRelianceDecision>).ToArray();
    }

    /// <inheritdoc />
    public Task<string?> ReceiptHashAsync(Guid documentId, CancellationToken ct) => db.Documents.AsNoTracking()
        .Where(job => job.Id == documentId).Select(job => job.Sha256).SingleOrDefaultAsync(ct);
}
