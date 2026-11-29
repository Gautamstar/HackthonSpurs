"""Exercise multi-row BOM recovery against synthetic transaction-local tables."""
import json
import os
import re
import subprocess
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SQL = ROOT / "backend/Adapters/HackthonSpurs.Persistence/Processing/PrintedBomRefreshSql.cs"
DOC = "aaaaaaaa-0000-4000-8000-000000000011"
PEER = "aaaaaaaa-0000-4000-8000-000000000012"
HASH = "encode(sha256(convert_to('{}'::jsonb::text,'UTF8')),'hex')"
WARNINGS = '["ocr_record_boundaries_unverified"]'
SUFFIX = "/printed-bom-component"


def setup():
    """Create synthetic receipts with raw and generic rows in session-local tables."""
    query = re.search(r'Append = """(.*?)""";', SQL.read_text(encoding="utf8"), re.S)[1].strip()
    return f"""
    BEGIN;
    SET LOCAL search_path = pg_temp;
    CREATE TEMP TABLE document_jobs ("Id" uuid PRIMARY KEY, "State" text, "ResultJson" jsonb);
    CREATE TEMP TABLE document_observation_runs (document_id uuid,projection_version int,source_fingerprint text,
      queue_state text,outcome text,reader_version text,issues jsonb,observed_rows int,row_count int,field_count int);
    CREATE TEMP TABLE document_observation_rows (document_id uuid,projection_version int,row_key text,ordinal int,
      kind text,scope_key text,label text,locator jsonb,issues jsonb,PRIMARY KEY(document_id,projection_version,row_key));
    CREATE TEMP TABLE document_observation_fields (document_id uuid,projection_version int,row_key text,ordinal int,
      field_name text,literal text,normalized text,unit text,source_status text,evidence jsonb);
    INSERT INTO document_jobs VALUES ('{DOC}','Completed','{{}}'),('{PEER}','Completed','{{}}');
    INSERT INTO document_observation_runs SELECT "Id",1,{HASH},'terminal','partial','base','{WARNINGS}',2,2,2
      FROM document_jobs;
    INSERT INTO document_observation_rows SELECT "Id",1,'line-1',1,'source_row',NULL,NULL,'{{}}','[]'
      FROM document_jobs;
    INSERT INTO document_observation_rows SELECT "Id",1,'line-2',2,'material',NULL,NULL,'{{}}','[]'
      FROM document_jobs;
    INSERT INTO document_observation_fields SELECT "Id",1,'line-1',1,'sourceText','Raw',NULL,NULL,'observed','[]'
      FROM document_jobs;
    INSERT INTO document_observation_fields SELECT "Id",1,'line-2',1,'partId','GENERIC-2',NULL,NULL,'candidate','[]'
      FROM document_jobs;
    PREPARE apply(uuid,int,text,jsonb,jsonb,text,int,text) AS {query};
    """


@unittest.skipUnless(os.getenv("BOM_TEST_POSTGRES_CONTAINER"), "Set a local test PostgreSQL container explicitly")
class PrintedBomRefreshGuard(unittest.TestCase):
    """Prove all-or-nothing append, exact-prefix fencing, and no changes to a peer receipt."""

    def test_guarded_append(self):
        """Check rejection, two appends in one statement, stable raw data and idempotence."""
        raw_field = dict(field="sourceText", literal="Raw", normalized=None, unit=None, status="observed", evidence=[])
        raw = dict(rowKey="line-1", kind="source_row", scopeKey=None, label=None, locator={},
                   issues=[], fields=[raw_field])
        generic = dict(raw, rowKey="line-2", kind="material",
                       fields=[dict(raw_field, field="partId", literal="GENERIC-2", status="candidate")])

        def material(number):
            """Model a cited structured component at the specified fake row ordinal."""
            field = dict(raw_field, field="partId", literal=f"PART-{number}", status="candidate")
            return dict(raw, rowKey=f"line-{number}{SUFFIX}", kind="material", fields=[field])

        def apply(*, prefix=raw, typed=generic, last=material(4), fingerprint=HASH, warnings=WARNINGS, reader="base"):
            """Invoke the production prepared SQL with synthetic expected rows and witnesses."""
            rows = json.dumps([prefix, typed, material(3), last])
            return f"EXECUTE apply('{DOC}',1,{fingerprint},'{rows}','{warnings}','{reader}',2,'{SUFFIX}');\n"

        check = f"""
        SELECT outcome,observed_rows,row_count,field_count FROM document_observation_runs
          WHERE document_id='{DOC}';
        SELECT string_agg(f.literal, ',' ORDER BY r.ordinal)
          FROM document_observation_rows r JOIN document_observation_fields f
          USING (document_id,projection_version,row_key) WHERE r.document_id='{DOC}';
        SELECT outcome,observed_rows,row_count,field_count FROM document_observation_runs
          WHERE document_id='{PEER}';
        SELECT count(*) FROM document_jobs WHERE "State"='Completed' AND "ResultJson"='{{}}';
        ROLLBACK;
        """
        attempts = (apply(prefix=dict(raw, label="altered")) + apply(prefix=dict(raw, fields=[]))
                    + apply(typed=dict(generic, fields=[dict(raw_field, literal="altered")]))
                    + apply(last=dict(material(4), rowKey="not-a-bom-key"))
                    + apply(fingerprint="'wrong'") + apply(warnings="[]") + apply(reader="wrong")
                    + f"""UPDATE document_jobs SET "ResultJson"='{{"changed":true}}' WHERE "Id"='{DOC}';\n"""
                    + apply() + f"""UPDATE document_jobs SET "ResultJson"='{{}}' WHERE "Id"='{DOC}';\n"""
                    + apply() + apply())
        completed = subprocess.run(["docker", "exec", "-i", os.environ["BOM_TEST_POSTGRES_CONTAINER"], "psql",
                                    "-X", "-qAt", "-v", "ON_ERROR_STOP=1", "-U", "documents", "-d", "documents"],
                                   check=True, input=setup() + attempts + check, text=True, capture_output=True)
        self.assertEqual(completed.stdout.splitlines(), ["f"] * 8 + ["t", "f", "partial|4|4|4",
                                                                  "Raw,GENERIC-2,PART-3,PART-4", "partial|2|2|2", "2"])


if __name__ == "__main__":
    unittest.main()
