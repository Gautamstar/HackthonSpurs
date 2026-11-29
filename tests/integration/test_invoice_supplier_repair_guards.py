"""Verify the guarded invoice supplier update with synthetic temporary PostgreSQL tables."""
import json
import os
from pathlib import Path
import re
import subprocess
import unittest

ROOT = Path(__file__).resolve().parents[2]
SQL = ROOT / "backend/Adapters/HackthonSpurs.Persistence/Processing/InvoiceSupplierRepairSql.cs"
DOC = "aaaaaaaa-0000-4000-8000-000000000061"
HASH = "encode(sha256(convert_to('{}'::jsonb::text,'UTF8')),'hex')"


@unittest.skipUnless(os.getenv("INVOICE_TEST_POSTGRES_CONTAINER"), "Select a local fixture PostgreSQL explicitly")
class InvoiceSupplierRepairGuard(unittest.TestCase):
    """Falsify unintended writes, including old-case drift, pinned sources and replay."""

    def test_one_exact_unpinned_field(self):
        """Use the production SQL on temp tables and confirm no persistent writes or changed source."""
        sql = re.search(r'Update = """(.*?)""";', SQL.read_text(encoding="utf8"), re.S)[1]
        setup = f"""
            BEGIN; SET LOCAL search_path=pg_temp;
            CREATE TEMP TABLE document_jobs ("Id" uuid PRIMARY KEY, "State" text, "ResultJson" jsonb);
            CREATE TEMP TABLE document_observation_runs (document_id uuid,projection_version int,source_fingerprint text,
              queue_state text,outcome text,reader_version text,issues jsonb,observed_rows int,row_count int,field_count int);
            CREATE TEMP TABLE document_observation_rows (document_id uuid,projection_version int,row_key text,ordinal int,
              kind text,scope_key text,label text,locator jsonb,issues jsonb);
            CREATE TEMP TABLE document_observation_fields (document_id uuid,projection_version int,row_key text,ordinal int,
              field_name text,literal text,normalized text,unit text,source_status text,evidence jsonb);
            CREATE TEMP TABLE candidate_review_sources ("DocumentId" uuid);
            CREATE TEMP TABLE private_product_lines (source_document_id uuid);
            CREATE TEMP TABLE private_product_links (source_document_id uuid);
            CREATE TEMP TABLE private_product_scopes (bom_document_id uuid);
            CREATE TEMP TABLE workspace_work_continuations (target jsonb);
            INSERT INTO document_jobs VALUES ('{DOC}','Completed','{{}}');
            INSERT INTO document_observation_runs VALUES ('{DOC}',1,{HASH},'terminal','available','fixture','[]',1,1,2);
            INSERT INTO document_observation_rows VALUES ('{DOC}',1,'item',1,'material',NULL,'ITEM','{{}}','[]');
            INSERT INTO document_observation_fields VALUES
              ('{DOC}',1,'item',1,'supplier','BUYER','BUYER',NULL,'candidate','[{{"scope":"old"}}]'),
              ('{DOC}',1,'item',2,'partId','ITEM','ITEM',NULL,'candidate','[]');
            PREPARE apply(uuid,int,text,jsonb,jsonb,text,text,text,int,jsonb) AS {sql};
        """
        original = dict(field="supplier", literal="BUYER", normalized="BUYER", unit=None,
                        status="candidate", evidence=[{"scope": "old"}])
        part = dict(original, field="partId", literal="ITEM", normalized="ITEM", evidence=[])
        corrected = dict(original, literal="Made-up Vendor", normalized="Made-up Vendor", evidence=[{"scope": "new"}])
        row = dict(rowKey="item", kind="material", scopeKey=None, label="ITEM", locator={}, issues=[],
                   fields=[original, part])

        def apply(*, fingerprint=HASH, before=row, ordinal=1):
            """Set only invented literal/precondition inputs for the production statement."""
            return (f"EXECUTE apply('{DOC}',1,{fingerprint},'{json.dumps([before])}','[]','fixture','available',"
                    f"'item',{ordinal},'{json.dumps(corrected)}');\n")

        checks = apply(fingerprint="'wrong'") + apply(before=dict(row, label="changed")) + apply(ordinal=2)
        for table in ("candidate_review_sources", "private_product_lines", "private_product_links",
                      "private_product_scopes", "workspace_work_continuations"):
            value = json.dumps({"doc": DOC}) if table == "workspace_work_continuations" else DOC
            checks += f"INSERT INTO {table} VALUES ('{value}');\n" + apply() + f"DELETE FROM {table};\n"
        checks += apply() + apply()
        checks += """
            SELECT literal,normalized,evidence::text FROM document_observation_fields ORDER BY ordinal;
            SELECT "State","ResultJson"::text FROM document_jobs;
            SELECT outcome,row_count,field_count FROM document_observation_runs;
            ROLLBACK;
        """
        container = os.environ["INVOICE_TEST_POSTGRES_CONTAINER"]
        run = subprocess.run(["docker", "exec", "-i", container, "psql", "-X", "-qAt", "-v", "ON_ERROR_STOP=1",
                              "-U", "documents", "-d", "documents"], input=setup+checks, capture_output=True, text=True)
        self.assertEqual(run.returncode, 0, run.stderr)
        self.assertEqual(run.stdout.splitlines(),
                         ["f"]*8+["t","f",'Made-up Vendor|Made-up Vendor|[{"scope": "new"}]',
                                  "ITEM|ITEM|[]", "Completed|{}", "available|1|2"])


if __name__ == "__main__":
    unittest.main(verbosity=2)
