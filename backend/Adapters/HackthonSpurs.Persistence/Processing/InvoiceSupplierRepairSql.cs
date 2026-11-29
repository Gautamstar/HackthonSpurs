namespace HackthonSpurs.Documents.Persistence.Processing;

/// <summary>Correct only an exact old unreviewed supplier field; never touch the original, other rows or stored decisions.</summary>
internal static class InvoiceSupplierRepairSql
{
    internal const string LockReferences = """
        SELECT set_config('lock_timeout', '2s', true);
        LOCK TABLE candidate_review_sources, private_product_lines, private_product_links,
          private_product_scopes, workspace_work_continuations IN SHARE ROW EXCLUSIVE MODE;
        """;

    internal const string Update = """
        WITH locked AS MATERIALIZED (
            SELECT r.document_id, r.projection_version, r.row_count, r.field_count
              FROM document_observation_runs r JOIN document_jobs j ON j."Id" = r.document_id
             WHERE r.document_id = $1 AND r.projection_version = $2 AND r.source_fingerprint = $3
               AND r.queue_state = 'terminal' AND j."State" = 'Completed' AND r.outcome = $7
               AND r.reader_version = $6 AND r.issues = $5 AND r.observed_rows = r.row_count
               AND r.row_count = jsonb_array_length($4)
               AND r.source_fingerprint = encode(sha256(convert_to(j."ResultJson"::text, 'UTF8')), 'hex')
               AND NOT EXISTS (SELECT 1 FROM candidate_review_sources WHERE "DocumentId" = r.document_id)
               AND NOT EXISTS (SELECT 1 FROM private_product_lines WHERE source_document_id = r.document_id)
               AND NOT EXISTS (SELECT 1 FROM private_product_links WHERE source_document_id = r.document_id)
               AND NOT EXISTS (SELECT 1 FROM private_product_scopes WHERE bom_document_id = r.document_id)
               AND NOT EXISTS (SELECT 1 FROM workspace_work_continuations WHERE target::text LIKE '%' || r.document_id::text || '%')
             FOR UPDATE OF r FOR SHARE OF j
        ), old AS MATERIALIZED (
            SELECT o.ordinal, jsonb_build_object('rowKey',o.row_key,'kind',o.kind,'scopeKey',o.scope_key,
                'label',o.label,'locator',o.locator,'issues',o.issues,'fields',f.items) AS entry, f.n
            FROM locked l JOIN document_observation_rows o USING (document_id,projection_version)
            CROSS JOIN LATERAL (
              SELECT coalesce(jsonb_agg(jsonb_build_object('field',v.field_name,'literal',v.literal,
                'normalized',v.normalized,'unit',v.unit,'status',v.source_status,'evidence',v.evidence)
                ORDER BY v.ordinal),'[]'::jsonb) AS items, count(*) AS n
              FROM document_observation_fields v WHERE v.document_id=o.document_id
                AND v.projection_version=o.projection_version AND v.row_key=o.row_key
            ) f
        ), candidate AS MATERIALIZED (
            SELECT l.* FROM locked l
            WHERE (SELECT count(*) FROM old) = l.row_count AND (SELECT sum(n) FROM old) = l.field_count
              AND NOT EXISTS (SELECT 1 FROM old WHERE entry IS DISTINCT FROM $4->(ordinal-1))
        ), changed AS (
            UPDATE document_observation_fields f
            SET literal = $10->>'literal', normalized = $10->>'normalized', evidence = $10->'evidence'
            FROM candidate c
            WHERE f.document_id = c.document_id AND f.projection_version = c.projection_version
              AND f.row_key = $8 AND f.ordinal = $9
              AND f.field_name = 'supplier' AND $10->>'field' = f.field_name
              AND f.source_status = 'candidate' AND $10->>'status' = f.source_status
              AND f.unit IS NOT DISTINCT FROM $10->>'unit'
              AND f.literal IS DISTINCT FROM $10->>'literal'
            RETURNING f.document_id
        ) SELECT count(*) = 1 FROM changed
        """;
}
