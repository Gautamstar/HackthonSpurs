using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace HackthonSpurs.Documents.Persistence.Commands;

/// <summary>Append product events transactionally without rewriting receipt evidence or the authorization history.</summary>
/// <param name="db">Request-scoped product and receipt database.</param>
public sealed class PostgresProductLineWriter(DocumentsDb db) : IProductLineWriter
{
    /// <inheritdoc />
    public Task LockPartAsync(string partId, CancellationToken ct) => db.Database.ExecuteSqlRawAsync(
        "SELECT pg_advisory_xact_lock(hashtextextended(lower({0}), 0))", [partId], ct);

    /// <inheritdoc />
    public async Task<ReviewResult<T>> InTransactionAsync<T>(Func<CancellationToken, Task<ReviewResult<T>>> command,
        CancellationToken ct) where T : class
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var result = await command(ct);
        if (result.Error is null) await transaction.CommitAsync(ct);
        return result;
    }

    /// <inheritdoc />
    public async Task<bool> LockLineAsync(Guid id, CancellationToken ct)
    {
        var rows = await db.Database.SqlQueryRaw<Guid>("SELECT id FROM private_product_lines WHERE id = {0} AND scope_id IS NULL FOR NO KEY UPDATE", id)
            .ToArrayAsync(ct);
        return rows.Length == 1;
    }

    /// <inheritdoc />
    public async Task LockReceiptsAsync(IEnumerable<Guid> documentIds, CancellationToken ct)
    {
        var ids = documentIds.Distinct().ToArray();
        if (ids.Length == 0) return;
        // Use the same row lock as candidate review appends; lock in database key order across all product lines.
        await db.Database.SqlQueryRaw<Guid>("""
            SELECT "Id" FROM document_jobs WHERE "Id" = ANY({0}::uuid[]) ORDER BY "Id" FOR NO KEY UPDATE
            """, ids).ToArrayAsync(ct);
    }

    /// <inheritdoc />
    public Task<ProductStored<ProductLine>?> FindCreateAsync(Guid operationId, CancellationToken ct) =>
        FindAsync<ProductLine>("""
            SELECT jsonb_build_object('value', payload, 'fingerprint', request_hash::text)::text AS "Value"
            FROM private_product_lines WHERE operation_id = {0} AND scope_id IS NULL
            """, ct, operationId);

    /// <inheritdoc />
    public async Task<bool> InsertLineAsync(ProductLine line, string fingerprint, CancellationToken ct)
    {
        var (product, item, _, _, _) = line.Identity;
        var source = new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = (object?)line.Source?.DocumentId ?? DBNull.Value };
        var payload = ProductProofJson.Write(line);
        return await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO private_product_lines (id, product_key, line_key, source_document_id, actor_id, operation_id, payload, request_hash)
            SELECT {0}, {1}, {2}, {3}, {4}, {5}, {6}::jsonb, {7}
            WHERE {3}::uuid IS NULL OR NOT EXISTS (
                SELECT 1 FROM private_product_lines scoped
                WHERE scoped.scope_id IS NOT NULL AND scoped.source_document_id = {3}
                    AND scoped.product_key = {1} AND scoped.line_key = {2}
            )
            ON CONFLICT DO NOTHING
            """, [line.Id, product, item, source, line.ActorId, line.OperationId, payload, fingerprint], ct) == 1;
    }

    /// <inheritdoc />
    public Task<ProductStored<ProductLink>?> FindLinkAsync(Guid id, Guid operationId, CancellationToken ct) =>
        FindAsync<ProductLink>("""
            SELECT jsonb_build_object('value', payload, 'fingerprint', request_hash::text)::text AS "Value"
            FROM private_product_links WHERE line_id = {0} AND operation_id = {1}
                AND EXISTS (SELECT 1 FROM private_product_lines WHERE id = {0} AND scope_id IS NULL)
            """, ct, id, operationId);

    /// <inheritdoc />
    public async Task<bool> InsertLinkAsync(Guid id, ProductLink link, string sourceHash, string rowKey,
        string fingerprint, CancellationToken ct)
    {
        var payload = ProductProofJson.Write(link);
        return await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO private_product_links (id, line_id, source_document_id, source_hash, row_key, actor_id,
                operation_id, payload, request_hash)
            VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, {7}::jsonb, {8})
            ON CONFLICT DO NOTHING
            """, [link.Id, id, link.Source.DocumentId, sourceHash, rowKey, link.ActorId, link.OperationId, payload, fingerprint], ct) == 1;
    }

    /// <inheritdoc />
    public Task<ProductStored<ProductRelianceDecision>?> FindDecisionAsync(Guid id, Guid operationId, CancellationToken ct) =>
        FindAsync<ProductRelianceDecision>("""
            SELECT jsonb_build_object('value', payload, 'fingerprint', request_hash::text)::text AS "Value"
            FROM private_product_reliance WHERE line_id = {0} AND operation_id = {1}
                AND EXISTS (SELECT 1 FROM private_product_lines WHERE id = {0} AND scope_id IS NULL)
            """, ct, id, operationId);

    /// <inheritdoc />
    public Task AppendDecisionAsync(Guid id, ProductRelianceDecision decision, string fingerprint, CancellationToken ct)
    {
        var payload = ProductProofJson.Write(decision);
        return db.Database.ExecuteSqlRawAsync("""
            INSERT INTO private_product_reliance (line_id, field, version, actor_id, operation_id, payload, request_hash)
            VALUES ({0}, {1}, {2}, {3}, {4}, {5}::jsonb, {6})
            """, [id, decision.Field, decision.Version, decision.ActorId, decision.OperationId, payload, fingerprint], ct);
    }

    /// <summary>Find one exact operation using a controlled raw query and separate parameters.</summary>
    private async Task<ProductStored<T>?> FindAsync<T>(string query, CancellationToken ct, params object[] parameters)
    {
        var rows = await db.Database.SqlQueryRaw<string>(query, parameters).ToArrayAsync(ct);
        return rows.Length == 0 ? null : ProductProofJson.Read<ProductStored<T>>(rows[0]);
    }
}
