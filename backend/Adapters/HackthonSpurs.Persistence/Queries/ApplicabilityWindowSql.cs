namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Seek independently bounded, disjoint recorded and provisional relationships in the current projection.</summary>
internal static class ApplicabilityWindowSql
{
    internal const string Select = """
        SELECT jsonb_build_object(
            'links', COALESCE((
                SELECT jsonb_agg(jsonb_build_object('line', p.line, 'link', p.link) ORDER BY p.id)
                FROM (SELECT * FROM recorded_links ORDER BY id LIMIT {9}) p
            ), '[]'::jsonb),
            'candidates', COALESCE((
                WITH matching_parts AS (
                    SELECT DISTINCT f.document_id, f.row_key
                    FROM document_observation_fields f
                    WHERE {3}::text IS NOT NULL AND f.projection_version = {0} AND f.field_name = 'partId'
                      AND f.source_status = 'candidate' AND f.normalized IS NOT NULL AND octet_length(f.normalized) <= 1024
                      AND f.normalized COLLATE "C" = {4} AND (f.document_id <> {2} OR f.row_key <> {1})
                ), candidate_rows AS MATERIALIZED (
                    SELECT r.*
                    FROM matching_parts m
                    JOIN document_observation_rows r ON r.document_id = m.document_id AND r.row_key = m.row_key
                        AND r.projection_version = {0}
                    WHERE r.kind = {3} AND EXISTS (
                        SELECT 1 FROM (
                            SELECT f.field_name, min(f.normalized COLLATE "C") AS normalized
                            FROM document_observation_fields f
                            WHERE (f.document_id,f.projection_version,f.row_key) =
                                  (r.document_id,r.projection_version,r.row_key)
                              AND f.literal IS NOT NULL AND f.field_name IN ('partId','productId','lineId','lotId','supplierId')
                            GROUP BY f.field_name
                            HAVING count(*) = 1 AND min(f.source_status) = 'candidate'
                        ) k
                        HAVING bool_or(k.field_name = 'partId' AND k.normalized = {4})
                           AND ((bool_or(k.field_name = 'productId' AND k.normalized = {5})
                                 AND bool_or(k.field_name = 'lineId' AND k.normalized = {6}))
                             OR (bool_or(k.field_name = 'lotId' AND k.normalized = {7})
                                 AND bool_or(k.field_name = 'supplierId' AND k.normalized = {8})))
                    ) AND NOT EXISTS (
                        SELECT 1 FROM matched_sides m JOIN recorded_links l USING (id)
                        WHERE m.is_evidence <> {11} AND m.document_id = r.document_id AND m.row_key = r.row_key
                    )
                ), current_runs AS MATERIALIZED (
                    SELECT run.document_id, run.source_fingerprint
                    FROM (SELECT DISTINCT document_id FROM candidate_rows) candidate
                    JOIN document_observation_runs run ON run.document_id = candidate.document_id
                        AND run.projection_version = {0} AND run.queue_state = 'terminal'
                    JOIN document_jobs job ON job."Id" = run.document_id AND job."State" = 'Completed'
                        AND run.source_fingerprint = encode(sha256(convert_to(job."ResultJson"::text, 'UTF8')), 'hex')
                ), selected AS (
                    SELECT r.*, run.source_fingerprint
                    FROM candidate_rows r JOIN current_runs run USING (document_id)
                    ORDER BY r.document_id, r.ordinal LIMIT {9}
                )
                SELECT jsonb_agg(jsonb_build_object(
                    'reference', jsonb_build_object('documentId', o.document_id, 'projectionVersion', o.projection_version,
                        'sourceFingerprint', o.source_fingerprint, 'rowKey', o.row_key, 'kind', o.kind,
                        'locator', o.locator, 'label', o.label),
                    'scopeKey', o.scope_key, 'fields', COALESCE(items.fields, '[]'::jsonb)) ORDER BY o.document_id, o.ordinal)
                FROM selected o
                LEFT JOIN LATERAL (
                    SELECT jsonb_agg(jsonb_build_object('field', f.field_name, 'literal', f.literal,
                        'normalized', f.normalized, 'unit', f.unit, 'status', f.source_status,
                        'evidence', f.evidence) ORDER BY f.ordinal) AS fields
                    FROM document_observation_fields f
                    WHERE (f.document_id,f.projection_version,f.row_key) =
                          (o.document_id,o.projection_version,o.row_key)
                ) items ON true
            ), '[]'::jsonb)
        )::text AS "Value"
        """;
}
