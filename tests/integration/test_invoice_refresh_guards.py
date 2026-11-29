"""Verify the invoice SQL against transaction-local synthetic shadow tables only."""
import json
import os
import re
import subprocess
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SQL = ROOT / "backend/Adapters/HackthonSpurs.Persistence/Processing/InvoiceRefreshSql.cs"
DOC = "aaaaaaaa-0000-4000-8000-000000000001"
HASH = "encode(sha256(convert_to('{}'::jsonb::text,'UTF8')),'hex')"
CAUTIONS = '["ocr_record_boundaries_unverified","unattributed_text"]'
ACTION_NEEDED = '["no_readable_text"]'


@unittest.skipUnless(os.getenv("INVOICE_TEST_POSTGRES_CONTAINER"), "Set a local test PostgreSQL container explicitly")
class InvoiceRefreshGuard(unittest.TestCase):
    """Validate source fencing, additive recovery, exact promotion and replay on synthetic temporary tables."""

    def test_append_then_promote(self):
        """Allow only the exact historical prefix or the unchanged complete snapshot for an available result."""
        query = re.search(r'Append = """(.*?)""";', SQL.read_text(encoding="utf8"), re.S)[1].strip()
        setup = f"""
        BEGIN;
        SET LOCAL search_path = pg_temp;
        CREATE TEMP TABLE document_jobs ("Id" uuid PRIMARY KEY, "State" text, "ResultJson" jsonb);
        CREATE TEMP TABLE document_observation_runs (document_id uuid,projection_version int,source_fingerprint text,
          queue_state text,outcome text,reader_version text,issues jsonb,observed_rows int,row_count int,field_count int);
        CREATE TEMP TABLE document_observation_rows (document_id uuid,projection_version int,row_key text,ordinal int,
          kind text,scope_key text,label text,locator jsonb,issues jsonb,PRIMARY KEY(document_id,projection_version,row_key));
        CREATE TEMP TABLE document_observation_fields (document_id uuid,projection_version int,row_key text,ordinal int,
          field_name text,literal text,normalized text,unit text,source_status text,evidence jsonb);
        INSERT INTO document_jobs VALUES ('{DOC}','Completed','{{}}');
        INSERT INTO document_observation_runs VALUES ('{DOC}',1,{HASH},'terminal','unclassified','test','{CAUTIONS}',1,1,1);
        INSERT INTO document_observation_rows VALUES ('{DOC}',1,'line-1',1,'source_row',NULL,NULL,'{{}}','["unattributed_text"]');
        INSERT INTO document_observation_fields VALUES ('{DOC}',1,'line-1',1,'sourceText','Raw',NULL,NULL,'observed','[]');
        PREPARE apply(uuid,int,text,jsonb,jsonb,text,text,text[]) AS {query};
        """
        field = dict(field="sourceText", literal="Raw", normalized=None, unit=None, status="observed", evidence=[])
        raw = dict(rowKey="line-1", kind="source_row", scopeKey=None, label=None, locator={},
                   issues=["unattributed_text"], fields=[field])
        part = dict(field, field="partId", literal="SYNTH", normalized="SYNTH", status="candidate")
        material = dict(raw, rowKey="line-1/invoice-item", kind="material", issues=[], fields=[part])

        def apply(prefix=raw, item=material, *, fingerprint=HASH, warnings=CAUTIONS, outcome="partial"):
            """Supply only fixed synthetic values as inputs to the production prepared statement."""
            rows = json.dumps([prefix, item])
            return (f"EXECUTE apply('{DOC}',1,{fingerprint},'{rows}','{warnings}','test','{outcome}',"
                    "array['ocr_record_boundaries_unverified','unattributed_text']);\n")

        append_checks = (apply(dict(raw, label="changed")) + apply(dict(raw, fields=[dict(field, evidence=[{}])]))
                         + apply(fingerprint="'wrong'") + apply(warnings="[]") + apply() + apply())
        append_summary = "SELECT outcome,row_count,field_count FROM document_observation_runs;\n"
        promote_checks = (
            apply(outcome="available", item=dict(material, fields=[dict(part, literal="different")]))
            + f"UPDATE document_observation_runs SET issues='{ACTION_NEEDED}';\n"
            + apply(warnings=ACTION_NEEDED, outcome="available")
            + f"UPDATE document_observation_runs SET issues='{CAUTIONS}';\n"
            + f"UPDATE document_observation_rows SET issues='{ACTION_NEEDED}' WHERE row_key='line-1';\n"
            + apply(dict(raw, issues=["no_readable_text"]), outcome="available")
            + """UPDATE document_observation_rows SET issues='["unattributed_text"]' WHERE row_key='line-1';
                UPDATE document_jobs SET "ResultJson"='{"changed":true}';
                """
            + apply(outcome="available")
            + """UPDATE document_jobs SET "ResultJson"='{}';\n"""
            + apply(outcome="available") + apply(outcome="available")
        )
        checks = """
        SELECT outcome,row_count,field_count,issues::text FROM document_observation_runs;
        SELECT count(*) FROM document_observation_rows;
        SELECT literal FROM document_observation_fields WHERE row_key='line-1';
        SELECT literal FROM document_observation_fields WHERE row_key='line-1/invoice-item';
        ROLLBACK;
        """
        container = os.environ["INVOICE_TEST_POSTGRES_CONTAINER"]
        completed = subprocess.run(["docker", "exec", "-i", container, "psql", "-X", "-qAt",
                                    "-v", "ON_ERROR_STOP=1", "-U", "documents", "-d", "documents"],
                                   check=True, input=setup+append_checks+append_summary+promote_checks+checks,
                                   text=True, capture_output=True)
        expected_issues = '["ocr_record_boundaries_unverified", "unattributed_text"]'
        self.assertEqual(completed.stdout.splitlines(), [
            "f", "f", "f", "f", "t", "f", "partial|2|2",
            "f", "f", "f", "f", "t", "f", f"available|2|2|{expected_issues}", "2", "Raw", "SYNTH",
        ])
