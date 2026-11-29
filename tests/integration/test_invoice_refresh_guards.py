"""Run the production append SQL against transaction-local, synthetic shadow tables only."""
import os
import re
import subprocess
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SQL = ROOT / "backend/Adapters/HackthonSpurs.Persistence/Processing/InvoiceRefreshSql.cs"
DOC = "aaaaaaaa-0000-4000-8000-000000000001"
HASH = "encode(sha256(convert_to('{}'::jsonb::text,'UTF8')),'hex')"


@unittest.skipUnless(os.getenv("INVOICE_TEST_POSTGRES_CONTAINER"), "Set a local test PostgreSQL container explicitly")
class InvoiceRefreshGuard(unittest.TestCase):
    """Validate refusal on mismatch, atomic addition, and idempotence without using application tables."""

    def test_append_only(self):
        """Only the exact historical prefix can acquire one material; old data or warnings are not rewritten."""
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
        INSERT INTO document_observation_runs VALUES ('{DOC}',1,{HASH},'terminal','unclassified','test','[]',1,1,1);
        INSERT INTO document_observation_rows VALUES ('{DOC}',1,'line-1',1,'source_row',NULL,NULL,'{{}}','[]');
        INSERT INTO document_observation_fields VALUES ('{DOC}',1,'line-1',1,'sourceText','Raw',NULL,NULL,'candidate','[]');
        PREPARE apply(uuid,int,text,jsonb,jsonb,text) AS {query};
        """
        import json
        field = dict(field="sourceText", literal="Raw", normalized=None, unit=None, status="candidate", evidence=[])
        raw = dict(rowKey="line-1", kind="source_row", scopeKey=None, label=None, locator={}, issues=[], fields=[field])
        material = dict(raw, rowKey="line-1/invoice-item", kind="material",
                        fields=[dict(field, field="partId", literal="SYNTH")])

        def apply(prefix, fingerprint=HASH, warnings="[]"):
            """Produce a parameterized prepared invocation using only fixed synthetic test literals."""
            rows = json.dumps([prefix, material])
            return f"EXECUTE apply('{DOC}',1,{fingerprint},'{rows}','{warnings}','test');\n"

        commands = (apply(dict(raw, label="changed")) + apply(dict(raw, fields=[dict(field, evidence=[{}])]))
                    + apply(raw, "'wrong'") + apply(raw, warnings='["other"]') + apply(raw) + apply(raw))
        checks = """
        SELECT outcome,row_count,field_count FROM document_observation_runs;
        SELECT count(*) FROM document_observation_rows;
        SELECT literal FROM document_observation_fields WHERE row_key='line-1';
        ROLLBACK;
        """
        container = os.environ["INVOICE_TEST_POSTGRES_CONTAINER"]
        completed = subprocess.run(["docker", "exec", "-i", container, "psql", "-X", "-qAt",
                                    "-v", "ON_ERROR_STOP=1", "-U", "documents", "-d", "documents"],
                                   check=True, input=setup+commands+checks, text=True, capture_output=True)
        self.assertEqual(completed.stdout.splitlines(), ["f","f","f","f","t","f","partial|2|2","2","Raw"])
