using HackthonSpurs.Application.Commands;
using HackthonSpurs.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace HackthonSpurs.Documents.Persistence.Commands;

/// <summary>Write only exact scoped pins and append-only case actions in the caller's transaction.</summary>
public sealed class PostgresProofCaseWriter(DocumentsDb db) : IProofCaseWriter
{
    /// <inheritdoc />
    public Task LockOperationAsync(Guid operationId, CancellationToken ct) => db.Database.ExecuteSqlRawAsync(
        "SELECT pg_advisory_xact_lock(hashtextextended({0}::text, 20261129))", [operationId], ct);

    /// <inheritdoc />
    public async Task<bool> LockTargetAsync(Guid id, CancellationToken ct) => (await db.Database.SqlQueryRaw<Guid>(
        "SELECT id FROM private_product_lines WHERE id = {0} FOR NO KEY UPDATE", id).ToArrayAsync(ct)).Length == 1;

    /// <inheritdoc />
    public async Task<ProductStored<ProofCaseEvent>?> FindAsync(Guid operationId, CancellationToken ct)
    {
        var saved = await db.Database.SqlQueryRaw<string>("""
            SELECT jsonb_build_object('fingerprint', request_hash, 'value', jsonb_build_object(
                'action', action, 'operationId', operation_id, 'eventId', event_id, 'lineId', line_id))::text AS "Value"
            FROM private_proof_case_actions WHERE operation_id = {0}
            """, operationId).ToArrayAsync(ct);
        return saved.Length == 0 ? null : ProductProofJson.Read<ProductStored<ProofCaseEvent>>(saved[0]);
    }

    /// <inheritdoc />
    public async Task<Guid?> EnsureScopeAsync(ApplicabilityRow row, ApplicabilityTrackerScope scope, CancellationToken ct)
    {
        var reference = row.Reference;
        if (row.ScopeKey is not { } key) return null;
        var citation = ProductProofJson.Write(new { reference.Locator, reference.RowKey });
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO private_product_scopes (id, bom_document_id, projection_version, scope_key,
                product_key, revision, source_fingerprint, citation)
            VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, {7}::jsonb)
            ON CONFLICT (bom_document_id, scope_key, product_key, revision) DO NOTHING
            """, [Guid.NewGuid(), scope.BomReceiptId, reference.ProjectionVersion, key, scope.ProductKey,
                scope.Revision, reference.SourceFingerprint, citation], ct);
        var ids = await db.Database.SqlQueryRaw<Guid>("""
            SELECT id AS "Value" FROM private_product_scopes
            WHERE bom_document_id = {0} AND scope_key = {1} AND product_key = {2} AND revision = {3}
                AND projection_version = {4} AND source_fingerprint = {5}
            """, scope.BomReceiptId, key, scope.ProductKey, scope.Revision, reference.ProjectionVersion,
            reference.SourceFingerprint).ToArrayAsync(ct);
        return ids.Length == 1 ? ids[0] : null;
    }

    /// <inheritdoc />
    public async Task<bool> InsertScopedAsync(ProductLine line, Guid scopeId, string rowKey, string fingerprint,
        CancellationToken ct) => await db.Database.ExecuteSqlRawAsync("""
        INSERT INTO private_product_lines (id, product_key, line_key, source_document_id, actor_id,
            operation_id, payload, request_hash, scope_id, scope_row_key)
        VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}::jsonb, {7}, {8}, {9})
        ON CONFLICT DO NOTHING
        """, [line.Id, line.Identity.ProductId, line.Identity.LineId, line.Source!.DocumentId, line.ActorId,
            line.OperationId, ProductProofJson.Write(line), fingerprint, scopeId, rowKey], ct) == 1;

    /// <inheritdoc />
    public async Task<bool> BindLegacyAsync(Guid lineId, Guid scopeId, string rowKey, CancellationToken ct) =>
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE private_product_lines line SET scope_id = {1}, scope_row_key = {2}
            WHERE id = {0} AND scope_id IS NULL AND NOT EXISTS (
                SELECT 1 FROM private_product_lines scoped WHERE scoped.scope_id = {1}
                    AND (scoped.scope_row_key = {2} OR scoped.line_key = line.line_key))
            """, [lineId, scopeId, rowKey], ct) == 1;

    /// <inheritdoc />
    public async Task<bool> AppendRenewalAsync(Guid lineId, ProductLink link, Guid parentId, string fingerprint,
        CancellationToken ct) => await db.Database.ExecuteSqlRawAsync("""
        INSERT INTO private_product_links (id, line_id, source_document_id, source_hash, row_key, actor_id,
            operation_id, payload, request_hash, renewed_from)
        SELECT {0}, parent.line_id, parent.source_document_id, parent.source_hash, parent.row_key, {1},
            {2}, {3}::jsonb, {4}, parent.id
        FROM private_product_links parent
        WHERE parent.id = {5} AND parent.line_id = {6} AND parent.source_document_id = {7}
        ON CONFLICT DO NOTHING
        """, [link.Id, link.ActorId, link.OperationId, ProductProofJson.Write(link), fingerprint, parentId, lineId,
            link.Source.DocumentId], ct) == 1;

    /// <inheritdoc />
    public Task JournalAsync(ProofCaseEvent saved, Guid actor, string reason, string fingerprint, CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync("""
            INSERT INTO private_proof_case_actions (operation_id, event_id, line_id, actor_id, action, reason, request_hash)
            VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6})
            """, [saved.OperationId, saved.EventId, saved.LineId, actor, saved.Action, reason, fingerprint], ct);
}
