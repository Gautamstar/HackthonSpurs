namespace HackthonSpurs.Documents.Persistence.Processing;

/// <summary>Fail closed on a changed source, row, field or warning before appending or promoting an invoice.</summary>
internal static class InvoiceRefreshSql
{
    internal const string Append = """
        WITH locked AS MATERIALIZED (
            SELECT r.document_id, r.projection_version, r.row_count, r.field_count, r.outcome
            FROM document_observation_runs r JOIN document_jobs j ON j."Id" = r.document_id
            WHERE r.document_id = $1 AND r.projection_version = $2 AND r.source_fingerprint = $3
              AND r.queue_state = 'terminal' AND j."State" = 'Completed'
              AND r.reader_version = $6 AND r.issues = $5 AND r.observed_rows = r.row_count
              AND r.source_fingerprint = encode(sha256(convert_to(j."ResultJson"::text, 'UTF8')), 'hex')
              AND ($7::text <> 'available' OR r.issues <@ to_jsonb($8::text[]))
              AND (
                r.outcome = 'unclassified' AND $7 IN ('partial','available')
                  AND r.row_count + 1 = jsonb_array_length($4)
                OR r.outcome = 'partial' AND $7 = 'available' AND r.row_count = jsonb_array_length($4)
              )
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
            SELECT l.*, $4->(l.row_count) AS entry FROM locked l
            WHERE (SELECT count(*) FROM old) = l.row_count AND (SELECT sum(n) FROM old) = l.field_count
              AND NOT EXISTS (SELECT 1 FROM old WHERE entry IS DISTINCT FROM $4->(ordinal-1)
                OR ($7 = 'available' AND NOT (entry->'issues' <@ to_jsonb($8::text[]))))
        ), inserted AS (
            INSERT INTO document_observation_rows
              (document_id,projection_version,row_key,ordinal,kind,scope_key,label,locator,issues)
            SELECT document_id,projection_version,entry->>'rowKey',row_count+1,entry->>'kind',
              entry->>'scopeKey',entry->>'label',entry->'locator',entry->'issues' FROM candidate
            WHERE outcome = 'unclassified' AND entry->>'kind' = 'material' AND entry->>'rowKey' IS NOT NULL
              AND ($7 <> 'available' OR entry->'issues' = '[]'::jsonb)
            ON CONFLICT DO NOTHING RETURNING document_id,projection_version,row_key
        ), fields AS (
            INSERT INTO document_observation_fields
              (document_id,projection_version,row_key,ordinal,field_name,literal,normalized,unit,source_status,evidence)
            SELECT i.document_id,i.projection_version,i.row_key,f.n::integer,f.v->>'field',
              f.v->>'literal',f.v->>'normalized',f.v->>'unit',f.v->>'status',f.v->'evidence'
            FROM inserted i JOIN candidate c USING (document_id,projection_version)
            CROSS JOIN LATERAL jsonb_array_elements(c.entry->'fields') WITH ORDINALITY AS f(v,n)
            RETURNING ordinal
        ), finished AS (
            UPDATE document_observation_runs r SET outcome=$7,
              observed_rows=r.observed_rows+CASE WHEN i.row_key IS NULL THEN 0 ELSE 1 END,
              row_count=r.row_count+CASE WHEN i.row_key IS NULL THEN 0 ELSE 1 END,
              field_count=r.field_count+(SELECT count(*)::integer FROM fields)
            FROM candidate c LEFT JOIN inserted i USING (document_id,projection_version)
            WHERE r.document_id=c.document_id AND r.projection_version=c.projection_version
              AND (i.row_key IS NOT NULL OR c.outcome = 'partial')
            RETURNING r.document_id
        ) SELECT EXISTS(SELECT 1 FROM finished)
        """;
}
