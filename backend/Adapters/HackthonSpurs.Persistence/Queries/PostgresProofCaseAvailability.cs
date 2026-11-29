using HackthonSpurs.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Check the explicit scoped-proof database switch and fail closed under the older uniqueness fences.</summary>
public sealed class PostgresProofCaseAvailability(DocumentsDb db) : IProofCaseAvailability
{
    /// <inheritdoc />
    public Task<bool> SwitchedAsync(CancellationToken ct) => db.Database.SqlQueryRaw<bool>("""
        SELECT (EXISTS (SELECT 1 FROM private_proof_switch WHERE version = 1) AND NOT EXISTS (
            SELECT 1 FROM pg_constraint WHERE
                (conrelid = 'private_product_lines'::regclass AND conname = 'private_product_lines_product_key_line_key_key') OR
                (conrelid = 'private_product_links'::regclass AND conname IN (
                    'private_product_links_line_id_source_hash_key', 'private_product_links_line_id_source_document_id_row_key_key'))
        )) AS "Value"
        """).SingleAsync(ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProofCaseAuditEvent>> RecentAsync(Guid lineId, int limit, CancellationToken ct)
    {
        var rows = await db.Database.SqlQueryRaw<string>("""
            SELECT jsonb_build_object('operationId', operation_id, 'eventId', event_id, 'action', action,
                'actorId', actor_id, 'reason', reason, 'recordedAt', recorded_at)::text AS "Value"
            FROM private_proof_case_actions WHERE line_id = {0}
            ORDER BY recorded_at DESC, operation_id LIMIT {1}
            """, lineId, limit).ToArrayAsync(ct);
        return rows.Select(ProductProofJson.Read<ProofCaseAuditEvent>).ToArray();
    }
}
