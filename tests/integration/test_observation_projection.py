"""Exercise the durable provisional projection through real PostgreSQL and managed local workers."""
import json
import unittest
import uuid

from observation_test_environment import MIGRATION, start_legacy, technical_digest, terminal_run
from observation_test_environment import upload, wait_for, wait_for_reading
import test_document_api as stack


class ObservationProjection(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Migrate a populated, disposable instance from the old application to the current source."""
        cls.addClassCleanup(stack.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
        start_legacy()
        cls.historical = upload("historical-synthetic.xlsx")
        wait_for_reading(cls.historical)
        cls.before = technical_digest(cls.historical)
        stack.compose("stop", "workbook-worker", "api")
        stack.compose("up", "--build", "--force-recreate", "-d", "--wait", "api", "workbook-worker")
        stack.DocumentsAPI.ready()

    def test_a_default_worker_projects_old_and_new_without_duplicate_rows(self):
        """Verify historical repair, new intake, row/field persistence and idempotent replay through restart."""
        self.assertEqual(stack.sql(f"""
            SELECT count(*) FROM "__EFMigrationsHistory" WHERE "MigrationId" = '{MIGRATION}';
            """), "1")
        key = str(uuid.uuid4())
        receipt = upload("current-synthetic.xlsx", key)
        wait_for_reading(receipt)
        for item in (self.historical, receipt):
            result = wait_for(lambda: terminal_run(item))
            self.assertEqual(result["attempt"], 1)
            self.assertIn(result["outcome"], {"available", "partial"})
            self.assertEqual(result["fingerprint"], technical_digest(item).split("/")[0])
            self.assertGreaterEqual(result["rows"], 8)
            self.assertGreaterEqual(result["fields"], 80)
            self.assertEqual(self.cited_value(item, "SYNTH-ROTOR-01", "G4"), "689.8")
            self.assertEqual(self.cited_value(item, "SYNTH-ROTOR-02", "G4"), "120")
        self.assertEqual(technical_digest(self.historical), self.before)
        before = terminal_run(receipt)
        stack.compose("restart", "workbook-worker")
        self.assertEqual(upload("same-idempotency-operation.xlsx", key), receipt)
        self.assertEqual(terminal_run(receipt), before)
        self.assertEqual(stack.sql(f"""
            SELECT count(*) FROM document_observation_runs WHERE document_id = '{receipt}';
            """), "1")

    def cited_value(self, receipt, sheet, address):
        """Read one synthetic extended cost with its exact sheet and A1 evidence."""
        return stack.sql(f"""
            SELECT MIN(f.literal) FROM document_observation_fields f
            CROSS JOIN LATERAL jsonb_array_elements(f.evidence) e
            WHERE f.document_id = '{receipt}' AND f.field_name = 'extendedCost'
              AND e->'locator'->>'sheet' = '{sheet}' AND e->'locator'->>'range' = '{address}';
            """)

    def test_b_two_unmounted_workers_repair_expired_and_refuse_changed_sources(self):
        """Exercise retry, attempt exhaustion and digest disagreement with isolated DB-only workers."""
        stack.ENV["OBS_TEST_DISABLED"] = "true"
        stack.compose("up", "-d", "--force-recreate", "--no-deps", "--no-build", "workbook-worker")
        retry, exhausted, drifted = [upload(f"queue-{i}.xlsx") for i in range(3)]
        for receipt in (retry, exhausted, drifted):
            wait_for_reading(receipt)
        self.assertEqual(stack.sql(f"""
            SELECT count(*) FROM document_observation_runs
            WHERE document_id IN ('{retry}', '{exhausted}', '{drifted}') AND queue_state = 'queued'
              AND source_fingerprint IS NOT NULL;
            """), "3")
        stack.sql(f"""
            UPDATE document_observation_runs
            SET queue_state = 'processing', lease_token = '{uuid.uuid4()}', lease_until = now() - interval '1 minute',
                attempt = CASE WHEN document_id = '{retry}' THEN 1 ELSE 3 END
            WHERE document_id IN ('{retry}', '{exhausted}');
            UPDATE document_observation_runs
            SET source_fingerprint = repeat('0', 64) WHERE document_id = '{drifted}';
            """)
        stack.compose("up", "-d", "--no-deps", "--no-build", "--scale", "observation-worker=2", "observation-worker")
        recovered = wait_for(lambda: terminal_run(retry))
        self.assertEqual(recovered["attempt"], 2)
        self.assertGreaterEqual(recovered["fields"], 80)
        for receipt, issue in ((exhausted, "lease_expired"), (drifted, "observation_source_changed")):
            result = wait_for(lambda: terminal_run(receipt))
            self.assertEqual((result["outcome"], result["issues"], result["rows"], result["fields"]),
                             ("unavailable", [issue], 0, 0))
            self.assertEqual(stack.sql(f"""
                SELECT count(*) FROM document_observation_rows WHERE document_id = '{receipt}';
                """), "0")
        probe = json.loads(stack.sql(f"""
            SELECT json_build_object('runs', count(*), 'rows', sum(row_count), 'fields', sum(field_count))
            FROM document_observation_runs WHERE document_id IN ('{retry}', '{exhausted}', '{drifted}');
            """))
        self.assertEqual(probe, {"runs": 3, "rows": recovered["rows"], "fields": recovered["fields"]})


if __name__ == "__main__":
    unittest.main(verbosity=2)
