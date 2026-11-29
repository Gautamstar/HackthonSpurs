-- Explicit S4 switch. NOT part of normal boot, migrations or deployment automation.
-- Only a separately authorized operator may run this after draining V0 and qualifying the exact rollback floor.
-- Historical V1 is not qualified for competing corrected origins. See docs/scoped-product-floor.md.
\set ON_ERROR_STOP on
BEGIN;
SET LOCAL lock_timeout = '5s';
SET LOCAL statement_timeout = '30s';
LOCK TABLE private_product_lines, private_product_links, private_proof_switch IN ACCESS EXCLUSIVE MODE;
DO $$
DECLARE broken_indexes integer;
BEGIN
    IF EXISTS (SELECT 1 FROM private_proof_switch) THEN
        RAISE EXCEPTION 'Scoped proof switch already recorded';
    END IF;

    SELECT count(*) INTO broken_indexes
    FROM (VALUES
        ('private_product_lines', 'ux_product_line_legacy_key'),
        ('private_product_lines', 'ux_product_line_scoped_key'),
        ('private_product_lines', 'ux_product_line_scoped_row'),
        ('private_product_links', 'ux_proof_link_one_successor'),
        ('private_product_links', 'ux_proof_link_root_hash'),
        ('private_product_links', 'ux_proof_link_root_row')
    ) AS expected(target_table, target_index)
    LEFT JOIN pg_index i ON i.indexrelid = to_regclass(expected.target_index)
        AND i.indrelid = to_regclass(expected.target_table)
        AND i.indisunique AND i.indisvalid AND i.indisready AND i.indpred IS NOT NULL
    WHERE i.indexrelid IS NULL;
    IF broken_indexes <> 0 OR EXISTS (SELECT 1 FROM private_product_links WHERE renewed_from IS NOT NULL) THEN
        RAISE EXCEPTION 'Scoped proof standby constraints are not in their expected pre-switch state';
    END IF;
END;
$$;

ALTER TABLE private_product_lines DROP CONSTRAINT private_product_lines_product_key_line_key_key;
ALTER TABLE private_product_links
    DROP CONSTRAINT private_product_links_line_id_source_hash_key,
    DROP CONSTRAINT private_product_links_line_id_source_document_id_row_key_key;
INSERT INTO private_proof_switch (version, applied_at) VALUES (1, clock_timestamp());
COMMIT;
