namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Compose a private generation-scoped evidence page with PostgreSQL predicates before the cursor and limit.</summary>
internal static class EvidenceDirectorySql
{
    internal const string List = """
        WITH documents AS NOT MATERIALIZED (
          SELECT d."Id" AS document_id, d."State" AS reading_state, d."MediaType" AS media_type, d."CreatedAt" AS created_at,
            run.projection_version,
            COALESCE(run.outcome,run.queue_state,CASE d."State" WHEN 'Failed' THEN 'unavailable'
              WHEN 'Completed' THEN 'awaiting_projection' WHEN 'Queued' THEN 'awaiting_reading'
              WHEN 'Processing' THEN 'awaiting_reading' ELSE 'unclassified' END) AS status,
            COALESCE(CASE WHEN d."FailureCode" IS NOT NULL THEN jsonb_build_array(d."FailureCode") END, run.issues, '[]'::jsonb) AS run_issues
          FROM document_jobs d LEFT JOIN document_observation_runs run
            ON run.document_id=d."Id" AND run.projection_version=$10
          WHERE ($6::uuid IS NULL OR d."Id"=$6)
        ), typed_rows AS NOT MATERIALIZED (
          SELECT d.*, r.row_key,r.scope_key,r.ordinal,r.kind,r.label,r.locator,r.issues
          FROM documents d JOIN document_observation_rows r USING(document_id,projection_version)
          WHERE ($7::text IS NULL OR r.scope_key=$7) AND ($1='exceptions' OR r.kind<>'header')
        ), typed_values AS NOT MATERIALIZED (
          SELECT f.* FROM document_observation_fields f WHERE f.projection_version=$10 AND f.field_name<>'sourceText'
        ), products AS NOT MATERIALIZED (
          SELECT DISTINCT ON (r.document_id,r.projection_version,r.scope_key,p.product_key,p.revision) r.*,p.product_key,p.revision,p.title
          FROM typed_rows r
          CROSS JOIN LATERAL (
            SELECT MIN(normalized) FILTER(WHERE field_name='productId') AS product_key,
              MIN(normalized) FILTER(WHERE field_name='revision') AS revision,
              MIN(literal) FILTER(WHERE field_name='productId') AS title
            FROM typed_values f WHERE f.document_id=r.document_id AND f.row_key=r.row_key
              AND f.field_name IN ('productId','revision') AND f.source_status='candidate'
            HAVING COUNT(DISTINCT normalized) FILTER(WHERE field_name='productId')=1
              AND COUNT(DISTINCT normalized) FILTER(WHERE field_name='revision')=1
          ) p
          WHERE $1 IN ('products','documents','exceptions') AND r.kind='material' AND r.scope_key IS NOT NULL
          ORDER BY r.document_id,r.projection_version,r.scope_key,p.product_key,p.revision,r.ordinal
        ), source AS NOT MATERIALIZED (
          SELECT d.document_id,d.reading_state,d.media_type,d.created_at,d.projection_version,d.status,
            NULL::text AS row_key,NULL::text AS scope_key,0 AS ordinal,
            COALESCE(t.kind,'document') AS kind,t.label,NULL::jsonb AS locator,d.run_issues AS issues,0 AS occurrence,t.scope_count
          FROM documents d
          LEFT JOIN LATERAL (
            SELECT CASE WHEN COUNT(DISTINCT facts.kind)>1 THEN 'mixed_document' ELSE MIN(facts.kind) END AS kind,
              CASE WHEN COUNT(DISTINCT facts.kind)=1 THEN MIN(facts.label) END AS label,
              COUNT(DISTINCT facts.physical_scope) AS scope_count
            FROM (
              SELECT 'bill_of_materials' AS kind,p.title AS label,
                JSONB_BUILD_ARRAY('bill_of_materials',p.scope_key,p.product_key,p.revision) AS physical_scope
              FROM products p WHERE p.document_id=d.document_id
              UNION ALL
              SELECT f.normalized,f.literal,CASE WHEN r.kind='declaration' AND r.scope_key IS NOT NULL
                THEN JSONB_BUILD_ARRAY('declaration',r.scope_key) END
              FROM typed_rows r JOIN typed_values f USING(document_id,projection_version,row_key)
              WHERE r.document_id=d.document_id AND r.kind IN ('declaration','document_context') AND f.field_name='documentType'
                AND f.source_status='candidate' AND f.normalized IN ('origin_certificate','supplier_declaration')
            ) facts
          ) t ON TRUE
          WHERE ($1='documents' OR $1='exceptions' AND d.status IN ('unavailable','unclassified'))
            AND ($7 IS NULL OR EXISTS (SELECT 1 FROM typed_rows rr WHERE rr.document_id=d.document_id))
          UNION ALL
          SELECT document_id,reading_state,media_type,created_at,projection_version,status,
            row_key,scope_key,ordinal,'product_revision',product_key,locator,issues,0,NULL::bigint FROM products WHERE $1='products'
          UNION ALL
          SELECT r.document_id,r.reading_state,r.media_type,r.created_at,r.projection_version,r.status,
            r.row_key,r.scope_key,r.ordinal,
            CASE $1 WHEN 'suppliers' THEN 'supplier_mention' WHEN 'certificates' THEN selected.normalized ELSE r.kind END,
            CASE WHEN $1='suppliers' THEN selected.literal
              WHEN r.kind IN ('material','declaration') THEN r.label
              ELSE (SELECT MIN(f.literal) FROM typed_values f WHERE f.document_id=r.document_id AND f.row_key=r.row_key
                AND f.field_name IN ('partId','productId','documentType') AND f.source_status='candidate') END,
            r.locator,r.issues,CASE WHEN $1='suppliers' THEN selected.ordinal ELSE 0 END,NULL::bigint
          FROM typed_rows r
          LEFT JOIN LATERAL (
            SELECT f.ordinal,f.literal,f.normalized FROM typed_values f
            WHERE f.document_id=r.document_id AND f.row_key=r.row_key AND
              ($1='suppliers' AND f.literal IS NOT NULL AND f.literal<>'' AND
                (f.field_name='supplier' OR f.field_name='supplierId' AND NOT EXISTS (
                    SELECT 1 FROM typed_values n WHERE n.document_id=r.document_id AND n.row_key=r.row_key
                      AND n.field_name='supplier' AND n.literal IS NOT NULL AND n.literal<>''))
              OR $1='certificates' AND f.field_name='documentType' AND f.source_status='candidate'
                AND f.normalized IN ('origin_certificate','supplier_declaration')
                AND NOT EXISTS (SELECT 1 FROM typed_values t WHERE t.document_id=r.document_id AND t.row_key=r.row_key
                  AND t.field_name='documentType' AND (
                    t.source_status='conflict' OR t.source_status='candidate' AND
                    (t.normalized<>f.normalized OR t.ordinal<f.ordinal))))
          ) selected ON $1 IN ('suppliers','certificates')
          WHERE $1='results' OR $1='materials' AND r.kind='material'
            OR $1='suppliers' AND selected.ordinal IS NOT NULL
            OR $1='certificates' AND r.kind='declaration' AND r.scope_key IS NOT NULL AND selected.ordinal IS NOT NULL
            OR $1='exceptions' AND (r.issues ?| $13 AND r.kind<>'document_context')
        ), matching AS MATERIALIZED (
          SELECT x.*, NULLIF(LEFT(x.label,$11),'') AS short_label,
            COALESCE(LOWER(NULLIF(LEFT(x.label,$11),'')),'') COLLATE "C" AS name_key,
            (x.label IS NULL OR x.label='') AS name_missing,
            ENCODE(SHA256(CONVERT_TO(JSONB_BUILD_ARRAY(x.document_id,
              CASE WHEN x.row_key IS NOT NULL THEN x.projection_version END,x.row_key,x.occurrence)::text,'UTF8')),'hex') AS item_id
          FROM source x
          WHERE ($4::text IS NULL OR x.status=$4) AND ($5::text IS NULL OR x.kind=$5) AND
            ($3::text IS NULL OR STRPOS(LOWER(x.label),LOWER($3))>0 OR STRPOS(LOWER(x.media_type),LOWER($3))>0
              OR EXISTS (
                SELECT 1 FROM typed_values f
                WHERE f.document_id=x.document_id AND f.projection_version=x.projection_version
                  AND (x.row_key IS NULL OR x.row_key=f.row_key)
                  AND ($7 IS NULL OR EXISTS (SELECT 1 FROM typed_rows r WHERE r.document_id=f.document_id AND r.row_key=f.row_key))
                  AND ($1<>'products' OR f.field_name IN ('productId','revision'))
                  AND (x.occurrence=0 OR x.occurrence=f.ordinal OR f.field_name='supplierId' AND (
                    SELECT COUNT(*) FROM typed_values n WHERE n.document_id=x.document_id AND n.row_key=x.row_key
                      AND n.field_name='supplier' AND n.literal IS NOT NULL AND n.literal<>'' )=1)
                  AND (STRPOS(LOWER(f.literal),LOWER($3))>0 OR STRPOS(LOWER(f.normalized),LOWER($3))>0)))
        ), anchor AS (
          SELECT created_at,name_key,name_missing,document_id,ordinal,occurrence,item_id FROM matching WHERE item_id=$9::text
        ), ordered AS (
          SELECT m.* FROM matching m LEFT JOIN anchor a ON TRUE
          WHERE $9 IS NULL OR a.item_id IS NOT NULL AND (
            CASE $2
              WHEN 'newest' THEN m.created_at<a.created_at
              WHEN 'oldest' THEN m.created_at>a.created_at
              WHEN 'name' THEN (m.name_missing,m.name_key)>(a.name_missing,a.name_key)
              WHEN 'name-desc' THEN m.name_missing>a.name_missing OR m.name_missing=a.name_missing AND m.name_key<a.name_key
            END OR (
              CASE WHEN $2 IN ('newest','oldest') THEN m.created_at=a.created_at
                ELSE (m.name_missing,m.name_key)=(a.name_missing,a.name_key) END
              AND (m.document_id,m.ordinal,m.occurrence,m.item_id)>(a.document_id,a.ordinal,a.occurrence,a.item_id)))
          ORDER BY
            CASE WHEN $2 IN ('name','name-desc') THEN m.name_missing END,
            CASE WHEN $2='name' THEN m.name_key END,
            CASE WHEN $2='name-desc' THEN m.name_key END DESC,
            CASE WHEN $2='oldest' THEN m.created_at END,
            CASE WHEN $2='newest' THEN m.created_at END DESC,
            m.document_id,m.ordinal,m.occurrence,m.item_id
          LIMIT $8
        )
        SELECT ($9 IS NULL OR EXISTS (SELECT 1 FROM anchor)),
          COALESCE((SELECT jsonb_agg(
            jsonb_build_object('id',p.item_id,'documentId',p.document_id,'projectionVersion',p.projection_version,
              'rowKey',p.row_key,'scopeKey',p.scope_key,'kind',p.kind,'label',p.short_label,'locator',p.locator,
              'readingState',p.reading_state,'status',p.status,'mediaType',p.media_type,'createdAt',p.created_at,
              'issues',p.issues,'scopeCount',p.scope_count,'fields',f.fields)
            ORDER BY CASE WHEN $2 IN ('name','name-desc') THEN p.name_missing END,
              CASE WHEN $2='name' THEN p.name_key END,CASE WHEN $2='name-desc' THEN p.name_key END DESC,
              CASE WHEN $2='oldest' THEN p.created_at END,CASE WHEN $2='newest' THEN p.created_at END DESC,
              p.document_id,p.ordinal,p.occurrence,p.item_id)
            FROM ordered p CROSS JOIN LATERAL (
              SELECT COALESCE(jsonb_agg(jsonb_build_object('field',f.field_name,'literal',f.literal,'normalized',f.normalized,
                'unit',f.unit,'status',f.source_status,'evidence',f.evidence) ORDER BY f.ordinal),'[]'::jsonb) AS fields
              FROM (SELECT f.* FROM typed_values f WHERE f.document_id=p.document_id AND f.row_key=p.row_key
                AND ($1<>'products' OR f.field_name IN ('productId','revision'))
                AND (p.occurrence=0 OR p.occurrence=f.ordinal OR f.field_name='supplierId' AND (
                  SELECT COUNT(*) FROM typed_values n WHERE n.document_id=p.document_id AND n.row_key=p.row_key
                    AND n.field_name='supplier' AND n.literal IS NOT NULL AND n.literal<>'' )=1)
                ORDER BY f.ordinal LIMIT $12) f
            ) f), '[]'::jsonb)::text
        """;
}
