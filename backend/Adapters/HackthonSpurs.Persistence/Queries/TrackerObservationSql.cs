namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Verify physical observations in one bounded batch using the selected native block and current technical result.</summary>
internal static class TrackerObservationSql
{
    internal const string Match = """
        WITH publication AS MATERIALIZED (
            SELECT run.document_id, run.projection_version, run.source_fingerprint
            FROM document_observation_runs run
            JOIN document_jobs job ON job."Id" = run.document_id
            WHERE run.document_id = {0} AND run.projection_version = {1}
              AND run.queue_state = 'terminal' AND job."State" = 'Completed'
              AND run.source_fingerprint = encode(sha256(convert_to(job."ResultJson"::text, 'UTF8')), 'hex')
        ), wanted AS MATERIALIZED (
            SELECT * FROM jsonb_to_recordset({10}::jsonb)
              AS row_input("row" integer, "firstCellColumn" integer, "lineId" text, "partId" text)
        ), physical AS MATERIALIZED (
            SELECT observed.row_key, observed.scope_key, observed.locator, selected.*, expected.*
            FROM publication selected
            JOIN document_observation_rows observed USING (document_id, projection_version)
            JOIN wanted expected ON observed.locator->>'row' = expected."row"::text
            WHERE observed.kind = {12} AND observed.locator->>'kind' = {11}
              AND (observed.locator->>'sheet') COLLATE "C" = {2}
              AND (observed.scope_key IS NULL OR observed.scope_key = {3})
              AND jsonb_typeof(observed.locator->'column') = 'number'
              AND (observed.locator->'column') BETWEEN to_jsonb({6}::int) AND to_jsonb({7}::int)
        ), verified AS (
            SELECT physical.*
            FROM physical
            WHERE physical.locator->>'column' = physical."firstCellColumn"::text
              AND (physical."lineId" IS NOT NULL OR physical."partId" IS NOT NULL)
              AND NOT EXISTS (
                  SELECT 1 FROM document_observation_fields field
                  WHERE field.document_id = physical.document_id AND field.projection_version = physical.projection_version
                    AND field.row_key = physical.row_key AND field.normalized IS NOT NULL
                    AND ((field.field_name = {15} AND field.normalized COLLATE "C" <> {3})
                      OR (field.field_name = {16} AND field.normalized COLLATE "C" <> {4}))
              )
              AND NOT EXISTS (
                  SELECT 1 FROM (VALUES ({13}::text, physical."lineId", {8}::int),
                                        ({14}::text, physical."partId", {9}::int)) AS anchor(field_name, value, col)
                  WHERE NOT EXISTS (
                      SELECT 1 FROM document_observation_fields field
                      WHERE field.document_id = physical.document_id AND field.projection_version = physical.projection_version
                        AND field.row_key = physical.row_key AND field.field_name = anchor.field_name
                        AND EXISTS (
                            SELECT 1 FROM jsonb_array_elements(field.evidence) AS heading
                            WHERE heading->'locator'->>'kind' = {11}
                              AND (heading->'locator'->>'sheet') COLLATE "C" = {2}
                              AND heading->'locator'->>'row' = {5}::text AND heading->'locator'->>'column' = anchor.col::text
                              AND heading->>'cellSource' = {18}
                        )
                        AND (anchor.value IS NULL OR (
                            field.source_status = {17} AND field.normalized COLLATE "C" = anchor.value COLLATE "C"
                            AND EXISTS (
                                SELECT 1 FROM jsonb_array_elements(field.evidence) AS data
                                WHERE data->'locator'->>'kind' = {11}
                                  AND (data->'locator'->>'sheet') COLLATE "C" = {2}
                                  AND data->'locator'->>'row' = physical."row"::text AND data->'locator'->>'column' = anchor.col::text
                                  AND data->>'cellSource' = {18}
                            )
                        ))
                  )
              )
        ), options AS (
            SELECT "row", count(*) AS count FROM physical GROUP BY "row"
        ), exact AS (
            SELECT "row", count(*) AS count, min(row_key) AS row_key, min(source_fingerprint) AS fingerprint
            FROM verified GROUP BY "row"
        )
        SELECT jsonb_build_object('row', wanted."row",
            'observation', CASE WHEN exact.count = 1 THEN jsonb_build_object(
                'documentId', {0}::uuid, 'projectionVersion', {1}::integer,
                'rowKey', exact.row_key, 'sourceFingerprint', exact.fingerprint) ELSE NULL END,
            'issue', CASE WHEN exact.count = 1 THEN NULL
                          WHEN exact.count > 1 OR options.count > 1 THEN {20}::text ELSE {19}::text END)::text AS "Value"
        FROM wanted LEFT JOIN options USING ("row") LEFT JOIN exact USING ("row")
        ORDER BY wanted."row"
        """;
}
