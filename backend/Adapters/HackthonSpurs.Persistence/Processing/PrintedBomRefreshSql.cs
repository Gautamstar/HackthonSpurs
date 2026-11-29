namespace HackthonSpurs.Documents.Persistence.Processing;

/// <summary>Fence an additive component refresh against the exact earlier generation, reader and source.</summary>
internal static class PrintedBomRefreshSql
{
    internal const string Append = """
        WITH locked AS MATERIALIZED (
            SELECT r.document_id, r.projection_version, r.row_count, r.field_count
            FROM document_observation_runs r JOIN document_jobs j ON j."Id" = r.document_id
            WHERE r.document_id = $1 AND r.projection_version = $2 AND r.source_fingerprint = $3
              AND r.queue_state = 'terminal' AND r.outcome IN ('unclassified','partial') AND j."State" = 'Completed'
              AND r.reader_version = $6 AND r.issues = $5 AND r.observed_rows = r.row_count
              AND r.row_count = $7 AND r.row_count < jsonb_array_length($4)
              AND r.source_fingerprint = encode(sha256(convert_to(j."ResultJson"::text, 'UTF8')), 'hex')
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
        ), additions AS MATERIALIZED (
            SELECT c.document_id,c.projection_version,v,n::integer
            FROM candidate c CROSS JOIN LATERAL jsonb_array_elements($4) WITH ORDINALITY AS inp(v,n)
            WHERE n > c.row_count
        ), inserted AS (
            INSERT INTO document_observation_rows
              (document_id,projection_version,row_key,ordinal,kind,scope_key,label,locator,issues)
            SELECT document_id,projection_version,v->>'rowKey',n,v->>'kind',
              v->>'scopeKey',v->>'label',v->'locator',v->'issues' FROM additions
            WHERE NOT EXISTS (SELECT 1 FROM additions a WHERE a.v->>'kind' IS DISTINCT FROM 'material'
                OR right(coalesce(a.v->>'rowKey',''),length($8)) <> $8)
            RETURNING document_id,projection_version,ordinal,row_key
        ), fields AS (
            INSERT INTO document_observation_fields
              (document_id,projection_version,row_key,ordinal,field_name,literal,normalized,unit,source_status,evidence)
            SELECT i.document_id,i.projection_version,i.row_key,f.n::integer,f.v->>'field',
              f.v->>'literal',f.v->>'normalized',f.v->>'unit',f.v->>'status',f.v->'evidence'
            FROM inserted i JOIN additions a ON i.document_id=a.document_id AND i.projection_version=a.projection_version
              AND i.ordinal=a.n
            CROSS JOIN LATERAL jsonb_array_elements(a.v->'fields') WITH ORDINALITY AS f(v,n)
            RETURNING ordinal
        ), finished AS (
            UPDATE document_observation_runs r SET outcome='partial',
              observed_rows=jsonb_array_length($4), row_count=jsonb_array_length($4),
              field_count=r.field_count+(SELECT count(*)::integer FROM fields)
            FROM candidate c WHERE r.document_id=c.document_id AND r.projection_version=c.projection_version
              AND EXISTS (SELECT 1 FROM inserted)
            RETURNING r.document_id
        ) SELECT EXISTS(SELECT 1 FROM finished)
        """;
}
