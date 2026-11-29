using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using Microsoft.EntityFrameworkCore;

namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Hydrate scope pins separately from existing append-only line payloads.</summary>
internal static class PostgresScopedProductLines
{
    internal const string Detail = """
        WITH selected AS (SELECT * FROM private_product_lines WHERE id = {0}), active_generation AS (SELECT {1} AS version)
        """;

    internal const string ForBom = """
        WITH selected AS (
            SELECT * FROM private_product_lines
            WHERE product_key = {0} AND source_document_id = {1} AND line_key = ANY({2}::text[])
        ), active_generation AS (SELECT {3} AS version)
        """;

    private const string Bind = """
        SELECT jsonb_build_object('line', line.payload, 'scope',
            CASE WHEN line.scope_id IS NULL THEN NULL ELSE jsonb_build_object(
                'id', pin.id, 'bomReceiptId', pin.bom_document_id, 'projectionVersion', pin.projection_version,
                'scopeKey', pin.scope_key, 'productKey', pin.product_key, 'revision', pin.revision,
                'sourceFingerprint', pin.source_fingerprint, 'rowKey', line.scope_row_key, 'locator', observation.locator,
                'current', COALESCE(
                    pin.projection_version = generation.version AND run.queue_state = 'terminal'
                    AND pin.source_fingerprint = run.source_fingerprint
                    AND pin.source_fingerprint = technical.fingerprint
                    AND observation.kind = 'material' AND observation.scope_key = pin.scope_key
                    AND EXISTS (SELECT 1 FROM document_observation_fields f
                        WHERE f.document_id = observation.document_id AND f.projection_version = observation.projection_version
                          AND f.row_key = observation.row_key AND f.field_name = 'productId'
                          AND f.source_status = 'candidate' AND f.normalized COLLATE "C" = pin.product_key)
                    AND EXISTS (SELECT 1 FROM document_observation_fields f
                        WHERE f.document_id = observation.document_id AND f.projection_version = observation.projection_version
                          AND f.row_key = observation.row_key AND f.field_name = 'revision'
                          AND f.source_status = 'candidate' AND f.normalized COLLATE "C" = pin.revision),
                    false)) END)::text AS "Value"
        FROM selected line CROSS JOIN active_generation generation
        LEFT JOIN private_product_scopes pin ON pin.id = line.scope_id
        LEFT JOIN (
            WITH current_receipts AS MATERIALIZED (
            SELECT job."Id" AS document_id,
                encode(sha256(convert_to(job."ResultJson"::text, 'UTF8')), 'hex') AS fingerprint
            FROM document_jobs job JOIN
                (SELECT DISTINCT source_document_id FROM selected WHERE scope_id IS NOT NULL) source
                ON source.source_document_id = job."Id"
            WHERE job."State" = 'Completed'
        )
            SELECT * FROM current_receipts
        ) technical ON technical.document_id = pin.bom_document_id
        LEFT JOIN document_observation_runs run ON run.document_id = pin.bom_document_id
            AND run.projection_version = pin.projection_version
        LEFT JOIN document_observation_rows observation ON observation.document_id = pin.bom_document_id
            AND observation.projection_version = pin.projection_version AND observation.row_key = line.scope_row_key
        ORDER BY line.line_key, line.id
        """;

    /// <summary>Read immutable lines in db selected by fixed SQL and parameters, returning associated scope pins on the read DTO only.</summary>
    internal static async Task<IReadOnlyList<ProductLine>> ReadAsync(DocumentsDb db, string selection, CancellationToken ct, params object[] args)
    {
        var values = await db.Database.SqlQueryRaw<string>(string.Concat(selection, Environment.NewLine, Bind), args).ToArrayAsync(ct);
        return values.Select(value =>
        {
            var stored = ProductProofJson.Read<ScopedLine>(value);
            return stored.Line with { Scope = stored.Scope };
        }).ToArray();
    }

    /// <summary>Read the independent line and scope objects without modifying the storage JSON for the line.</summary>
    private sealed record ScopedLine(ProductLine Line, ProductScopeBinding? Scope);
}
