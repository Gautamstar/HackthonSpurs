namespace HackthonSpurs.Documents.Persistence.Processing;

/// <summary>Database statements for bounded reconciliation and fenced publication.</summary>
internal static class ObservationJobSql
{
    // Walk at most one page of the existing receipt PK, including nonterminal rows. A later
    // sweep catches completions behind this cursor from old readers. The high watermark makes
    // each pass finite even while new receipts are admitted.
    internal const string Seed = """
        WITH sweep AS MATERIALIZED (
            SELECT s.projection_version, s.after_id, COALESCE(s.upper_id,
                (SELECT "Id" FROM document_jobs ORDER BY "Id" DESC LIMIT 1)) AS high_id
            FROM document_observation_sweeps s
            WHERE s.projection_version = $1 AND s.next_sweep_at <= statement_timestamp()
            FOR UPDATE SKIP LOCKED
        ), batch AS MATERIALIZED (
            SELECT b."Id", b."State" FROM sweep s CROSS JOIN LATERAL (
                SELECT j."Id", j."State" FROM document_jobs j
                WHERE j."Id" > COALESCE(s.after_id, '00000000-0000-0000-0000-000000000000'::uuid)
                AND j."Id" <= s.high_id ORDER BY j."Id" LIMIT $2
            ) b
        ), queued AS (
            INSERT INTO document_observation_runs (document_id, projection_version)
            SELECT "Id", $1 FROM batch WHERE "State" = 'Completed'
            ON CONFLICT (document_id, projection_version) DO NOTHING
        ), progress AS (
            SELECT count(*) = $2 AS more, (SELECT "Id" FROM batch ORDER BY "Id" DESC LIMIT 1) AS last_id FROM batch
        )
        UPDATE document_observation_sweeps s SET
            after_id = CASE WHEN p.more AND p.last_id <> w.high_id THEN p.last_id END,
            upper_id = CASE WHEN p.more AND p.last_id <> w.high_id THEN w.high_id END,
            next_sweep_at = clock_timestamp() + CASE WHEN p.more AND p.last_id <> w.high_id
                THEN interval '0 seconds' ELSE $3::interval END
        FROM progress p CROSS JOIN sweep w WHERE s.projection_version = w.projection_version
        """;

    // Pick overdue leases first, then one ready run. Partial indexes limit both ordered probes.
    internal const string Claim = """
        WITH expired AS MATERIALIZED (
            SELECT document_id, attempt FROM document_observation_runs
            WHERE projection_version = $1 AND queue_state = 'processing' AND lease_until <= statement_timestamp()
            ORDER BY lease_until, document_id LIMIT 1 FOR UPDATE SKIP LOCKED
        ), ready AS MATERIALIZED (
            SELECT document_id, attempt FROM document_observation_runs
            WHERE projection_version = $1 AND queue_state = 'queued' AND ready_at <= statement_timestamp()
              AND NOT EXISTS (SELECT 1 FROM expired)
            ORDER BY ready_at, document_id LIMIT 1 FOR UPDATE SKIP LOCKED
        ), active AS (
            SELECT * FROM expired UNION ALL SELECT * FROM ready
        ), reading AS MATERIALIZED (
            SELECT a.document_id, j."ResultJson"::text AS source_json
            FROM active a LEFT JOIN document_jobs j ON j."Id" = a.document_id AND j."State" = 'Completed'
            WHERE a.attempt < $2
        ), source AS MATERIALIZED (
            SELECT document_id, source_json, encode(sha256(convert_to(source_json, 'UTF8')), 'hex') AS source_hash
            FROM reading
        )
        UPDATE document_observation_runs r SET
            queue_state = CASE WHEN r.attempt >= $2 THEN 'terminal' ELSE 'processing' END,
            attempt = LEAST(r.attempt + 1, $2),
            lease_token = CASE WHEN r.attempt < $2 THEN $3::uuid END,
            lease_until = CASE WHEN r.attempt < $2 THEN clock_timestamp() + $4::interval END,
            terminal_at = CASE WHEN r.attempt >= $2 THEN clock_timestamp() END,
            outcome = CASE WHEN r.attempt >= $2 THEN $6::text END,
            issues = CASE WHEN r.attempt >= $2 THEN jsonb_build_array($7::text) ELSE '[]'::jsonb END,
            source_fingerprint = COALESCE(r.source_fingerprint, s.source_hash)
        FROM active a LEFT JOIN source s ON s.document_id = a.document_id
        WHERE r.document_id = a.document_id AND r.projection_version = $1
        RETURNING r.document_id, r.lease_token, r.attempt, r.source_fingerprint, s.source_hash,
            CASE WHEN r.source_fingerprint = s.source_hash AND octet_length(s.source_json) <= $5 THEN s.source_json END
        """;

    // Every insert is derived from the single fenced run transition, not the caller's possession
    // of a receipt ID. A constraint failure rolls back both the run and all new rows/fields.
    internal const string Finish = """
        WITH source AS MATERIALIZED (
            SELECT encode(sha256(convert_to("ResultJson"::text, 'UTF8')), 'hex') AS source_hash
            FROM document_jobs WHERE "Id" = $1 AND "State" = 'Completed' FOR SHARE
        ), finished AS (
            UPDATE document_observation_runs r SET
                queue_state = CASE WHEN $7::interval IS NULL THEN 'terminal' ELSE 'queued' END,
                ready_at = clock_timestamp() + COALESCE($7::interval, interval '0 seconds'),
                lease_token = NULL, lease_until = NULL,
                terminal_at = CASE WHEN $7::interval IS NULL THEN clock_timestamp() END,
                outcome = CASE WHEN $7::interval IS NULL THEN $8::text END,
                reader_version = $9,
                issues = $10,
                observed_rows = $11, row_count = $12, field_count = $13
            WHERE r.document_id = $1 AND r.projection_version = $2 AND r.queue_state = 'processing'
              AND r.lease_token = $3 AND r.lease_until > clock_timestamp()
              AND r.source_fingerprint IS NOT DISTINCT FROM $4
              AND (SELECT source_hash FROM source) IS NOT DISTINCT FROM $5
            RETURNING r.document_id, r.projection_version, r.queue_state
        ), batch AS MATERIALIZED (
            SELECT f.document_id, f.projection_version, r.entry, r.ordinal
            FROM finished f CROSS JOIN jsonb_array_elements($6) WITH ORDINALITY AS r(entry, ordinal)
            WHERE f.queue_state = 'terminal'
        ), inserted_rows AS (
            INSERT INTO document_observation_rows
              (document_id, projection_version, row_key, ordinal, kind, scope_key, label, locator, issues)
            SELECT document_id, projection_version, entry->>'rowKey', ordinal::integer, entry->>'kind',
                entry->>'scopeKey', entry->>'label', entry->'locator', entry->'issues'
            FROM batch RETURNING document_id, projection_version, row_key, ordinal
        ), inserted_fields AS (
            INSERT INTO document_observation_fields
                (document_id, projection_version, row_key, ordinal, field_name, literal, normalized, unit, source_status, evidence)
            SELECT r.document_id, r.projection_version, r.row_key, f.ordinal::integer,
                f.entry->>'field', f.entry->>'literal', f.entry->>'normalized', f.entry->>'unit',
                f.entry->>'status', f.entry->'evidence'
            FROM inserted_rows r JOIN batch b USING (document_id, projection_version, ordinal)
            CROSS JOIN LATERAL jsonb_array_elements(b.entry->'fields') WITH ORDINALITY AS f(entry, ordinal)
        )
        SELECT EXISTS (SELECT 1 FROM finished)
        """;
}
