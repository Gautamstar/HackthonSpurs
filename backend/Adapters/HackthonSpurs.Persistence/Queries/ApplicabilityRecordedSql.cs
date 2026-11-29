namespace HackthonSpurs.Documents.Persistence.Queries;

/// <summary>Locate historical associations by saved cited source evidence before capping either read window.</summary>
internal static class ApplicabilityRecordedSql
{
    // Link payloads use web JSON; immutable candidate snapshots use the default CLR member names.
    internal const string Edges = """
        WITH related_links AS MATERIALIZED (
            SELECT link.id, line.payload AS line, link.payload AS link, line.source_document_id AS bom_document_id,
                link.source_document_id AS evidence_document_id
            FROM private_product_links link JOIN private_product_lines line ON line.id = link.line_id
            WHERE link.line_id = {10}::uuid OR ({11} AND link.source_document_id = {2})
        ), ends AS (
            SELECT l.id, e.is_evidence, e.document_id, e.location, e.pins
            FROM related_links l
            CROSS JOIN LATERAL (VALUES
                (true, l.evidence_document_id, l.link->'location', l.link->'source'->'assertions'),
                (false, l.bom_document_id, l.line->'location', l.line->'source'->'assertions'))
                e(is_evidence, document_id, location, pins)
            WHERE (e.is_evidence OR {11}) AND e.document_id IS NOT NULL AND jsonb_typeof(e.pins) = 'array'
        ), matched_sides AS MATERIALIZED (
            SELECT e.id, e.is_evidence, r.document_id, r.row_key
            FROM ends e JOIN document_observation_rows r
                ON r.document_id = e.document_id AND r.projection_version = {0}
            WHERE (NOT {11} OR NOT e.is_evidence OR r.row_key = {1})
              AND CASE r.locator->>'kind'
                    WHEN 'cells' THEN r.locator->>'sheet' = e.location->>'sheet'
                        AND r.locator->>'row' = e.location->>'row'
                    WHEN 'page' THEN r.locator->>'page' = e.location->>'page'
                        AND r.locator->>'fragment' = e.location->>'fragmentOrdinal'
                        AND CASE WHEN e.location->>'geometry' = 'true'
                            THEN r.locator->>'row' ELSE r.locator->>'line' END = e.location->>'rowLine'
                    ELSE false
                  END
              AND EXISTS (
                SELECT 1 FROM jsonb_array_elements(e.pins) pin
                LEFT JOIN candidate_review_sources saved ON saved."DocumentId" = r.document_id
                    AND saved."AssertionId" = pin->>'assertionId'
                HAVING bool_or(saved."SourceJson"->>'Field' IN ('partId','productId'))
                   AND bool_and(COALESCE(CASE r.locator->>'kind'
                        WHEN 'cells' THEN EXISTS (
                            SELECT 1 FROM document_observation_fields f
                            CROSS JOIN LATERAL jsonb_array_elements(f.evidence) observed
                            CROSS JOIN LATERAL jsonb_array_elements(saved."SourceJson"->'Evidence') legacy
                            WHERE (f.document_id,f.projection_version,f.row_key) =
                                  (r.document_id,r.projection_version,r.row_key)
                                AND observed->'locator'->>'kind' = 'cells' AND legacy->'Locator'->>'Kind' = 'cells'
                                AND observed->'locator'->>'row' = r.locator->>'row'
                                AND observed->'locator'->>'sheet' = legacy->'Locator'->>'Sheet'
                                AND observed->'locator'->>'range' = legacy->'Locator'->>'Range'
                                AND observed->>'excerpt' = legacy->>'Excerpt')
                        WHEN 'page' THEN
                            saved."SourceJson"->'RowContext'->>'Page' = e.location->>'page'
                            AND saved."SourceJson"->'RowContext'->>'FragmentOrdinal' = e.location->>'fragmentOrdinal'
                            AND saved."SourceJson"->'RowContext'->>'HeaderLine' = e.location->>'headerLine'
                            AND saved."SourceJson"->'RowContext'->>'RowLine' = e.location->>'rowLine'
                            AND COALESCE(saved."SourceJson"->'RowContext'->>'Geometry', 'false') =
                                COALESCE(e.location->>'geometry', 'false')
                        ELSE false END, false))
              )
        ), recorded_links AS MATERIALIZED (
            SELECT l.id, l.line, l.link
            FROM related_links l
            WHERE NOT {11} OR EXISTS (
                SELECT 1 FROM matched_sides m WHERE m.id = l.id AND m.is_evidence AND m.row_key = {1})
        )
        """;
}
