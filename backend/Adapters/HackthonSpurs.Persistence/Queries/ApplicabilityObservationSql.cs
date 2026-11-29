namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Bound positional and exact-key evidence searches before serializing source fields.</summary>
internal static class ApplicabilityObservationSql
{
    internal const string Exact = """
        WITH selected AS (
            SELECT r.*, run.source_fingerprint
            FROM document_observation_rows r JOIN document_observation_runs run USING (document_id, projection_version)
            JOIN document_jobs job ON job."Id" = r.document_id AND job."State" = 'Completed'
                AND run.source_fingerprint = encode(sha256(convert_to(job."ResultJson"::text, 'UTF8')), 'hex')
            WHERE r.document_id = {0} AND r.projection_version = {1} AND r.row_key = {2}
                AND run.queue_state = 'terminal'
        )
        """;

    internal const string Physical = """
        WITH selected AS (
            SELECT r.*, run.source_fingerprint
            FROM document_observation_rows r JOIN document_observation_runs run USING (document_id, projection_version)
            JOIN document_jobs job ON job."Id" = r.document_id AND job."State" = 'Completed'
                AND run.source_fingerprint = encode(sha256(convert_to(job."ResultJson"::text, 'UTF8')), 'hex')
            WHERE r.document_id = {0} AND r.projection_version = {1} AND run.queue_state = 'terminal'
              AND CASE WHEN {2}::text IS NOT NULL THEN r.locator->>'sheet' = {2} AND r.locator->>'row' = {3}
                  ELSE r.locator->>'page' = {4} AND r.locator->>'fragment' = {5}
                      AND CASE WHEN {6} THEN r.locator->>'row' = {7} ELSE r.locator->>'line' = {7} END
                  END
            ORDER BY r.ordinal LIMIT {8}
        )
        """;

    internal const string Payload = """
        SELECT jsonb_build_object(
            'reference', jsonb_build_object(
                'documentId', o.document_id, 'projectionVersion', o.projection_version,
                'sourceFingerprint', o.source_fingerprint, 'rowKey', o.row_key, 'kind', o.kind,
                'locator', o.locator, 'label', o.label),
            'scopeKey', o.scope_key, 'fields', COALESCE(items.fields, '[]'::jsonb))::text AS "Value"
        FROM selected o
        LEFT JOIN LATERAL (
            SELECT jsonb_agg(jsonb_build_object(
                'field', f.field_name, 'literal', f.literal, 'normalized', f.normalized, 'unit', f.unit,
                'status', f.source_status, 'evidence', f.evidence) ORDER BY f.ordinal) AS fields
            FROM document_observation_fields f
            WHERE f.document_id = o.document_id AND f.projection_version = o.projection_version AND f.row_key = o.row_key
        ) items ON true
        ORDER BY o.document_id, o.ordinal
        """;
}
