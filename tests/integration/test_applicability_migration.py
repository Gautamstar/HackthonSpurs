"""Exercise the S2 index migration against populated S1 with real lock contention and prior API rollback."""
import json
import os
from pathlib import Path
import secrets
import subprocess
from tempfile import TemporaryDirectory
import time
import unittest
from urllib.parse import urlencode
from uuid import UUID, uuid4

from document_fixtures import form
from origin_vault_coverage_probe import DECLARATION, IDENTITY, decisions, review_row, value
from origin_vault_fixtures import PRODUCT, XLSX, certificates, clean_bom
from origin_vault_recovery_fixture import LEGACY, OBSERVATIONS, ROOT, RecoveryStack, prepare_scratch
from workspace_client import REQUEST_HEADER, api_json, call, session

S1 = "993f9ef3fe507d7f13199df88b7891ad0e2f4ff6"
MIGRATION = "20261129100100_ApplicabilityIndexes"
INDEX_STATUS = """
    SELECT c.relname || ':' || i.indisvalid || ':' || i.indisready FROM pg_index i
    JOIN pg_class c ON c.oid = i.indexrelid
    WHERE c.relname IN ('ix_applicability_part', 'ix_applicability_reverse_link') ORDER BY c.relname;
"""
WAITING = """
    SELECT count(*) FROM pg_locks WHERE relation='private_product_links'::regclass
    AND mode='ShareLock' AND NOT granted;
"""


def wait(probe, predicate, description, timeout=60):
    """Check a local synthetic condition from probe until predicate is true or the given timeout elapses."""
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        observed = probe()
        if predicate(observed):
            return observed
        time.sleep(.18)
    raise AssertionError(description)


class ApplicabilityMigration(unittest.TestCase):
    def prepare(self):
        """Create one disposable local DB and S3 endpoint, and build from the exact tracked S1 ancestor."""
        subprocess.run(["git", "merge-base", "--is-ancestor", S1, "HEAD"], cwd=ROOT, check=True)
        local = ROOT / ".local"
        local.mkdir(exist_ok=True)
        temporary = TemporaryDirectory(prefix="s2-index-migration-", dir=local)
        self.addCleanup(temporary.cleanup)
        scratch = Path(temporary.name)
        self.prior = prepare_scratch(scratch, S1)
        self.password = secrets.token_urlsafe(32)
        self.stack = RecoveryStack(scratch, self.password, os.environ.get("RECOVERY_SOURCE_SUBNET"))
        self.addCleanup(self.stack.run, "down", "-v", "--remove-orphans", "--rmi", "local")
        self.stack.start_storage()
        self.base = self.stack.start_api("workbook-worker", prior=self.prior)
        return self.sign_in()

    def sign_in(self):
        """Authenticate to the current loopback API after migrations finish, without reusing prior sessions."""
        def available():
            """Return readiness only for the expected anonymous workspace response."""
            try:
                return api_json(self.base, "/api/auth/me")[0] == 401
            except (OSError, ValueError):
                return False
        wait(available, bool, "Disposable API did not start")
        return session(self.base, "qa-restore", self.password)

    def request(self, cookie, path, data=None, status=200):
        """Call path under cookie and assert status without printing payloads."""
        actual, _, body = api_json(self.base, path, data, cookie)
        self.assertEqual(actual, status)
        return body

    def upload(self, cookie, name, source):
        """Wait for real native reading and a terminal observation on a generated source."""
        body, media = form([("file", name, XLSX, source)])
        http, _, result = call(self.base, "/api/documents", body, {
            **REQUEST_HEADER, "Cookie": cookie, "Content-Type": media, "Idempotency-Key": str(uuid4())})
        self.assertEqual(http, 202)
        receipt = str(UUID(result["id"]))
        wait(lambda: self.stack.sql(f"SELECT queue_state FROM document_observation_runs WHERE document_id='{receipt}';"),
             lambda s: s == "terminal", "Expected an S1 observation from a native workbook")
        return receipt

    def seed(self, admin):
        """Populate both index targets plus genuine receipt, review, line and link history before upgrade."""
        bom = self.upload(admin, "invented-bom.xlsx", clean_bom())
        certificate = self.upload(admin, "invented-attestation.xlsx", certificates())
        anchor = review_row(self.request, admin, bom, PRODUCT, 4)
        claims = review_row(self.request, admin, certificate, "Synthetic declaration", 2)
        reference = decisions(self.request, admin, bom, anchor, IDENTITY)
        evidence = decisions(self.request, admin, certificate, claims, DECLARATION)
        line = self.request(admin, "/api/product-lines",
                            dict(operationId=str(uuid4()), source=reference, reason="Invented parts baseline"))
        line_path = f'/api/product-lines/{line["id"]}'
        self.request(admin, line_path + "/links",
                     dict(operationId=str(uuid4()), source=evidence, reason="Invented explicit application"))
        self.assertEqual(self.stack.sql("SELECT count(*) FROM private_product_links;"), "1")
        review = f'/api/documents/{certificate}/reviews/{claims["declaredOrigin"]["assertionId"]}'
        routes = [f"/api/documents/{bom}/result", f"/api/documents/{certificate}/result", review, line_path]
        return bom, certificate, {path: self.request(admin, path) for path in routes}

    def prove_atomic_lock_timeout(self):
        """Block the second index's SHARE lock, require actual EF failure, then release the fixture transaction."""
        stack = self.stack
        stack.run("build", "api")
        tag = "s2-lock-" + uuid4().hex
        command = [*stack.compose, "exec", "-T", "-e", f"PGAPPNAME={tag}", "postgres", "psql", "-XAtq",
                   "-v", "ON_ERROR_STOP=1", "-U", "documents", "-d", "documents", "-c",
                   "BEGIN; LOCK TABLE private_product_links IN ROW EXCLUSIVE MODE; SELECT pg_sleep(45); ROLLBACK;"]
        proc = subprocess.Popen(command, cwd=ROOT, env=stack.env,
                                stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        try:
            wait(lambda: stack.sql(f"""
                SELECT count(*) FROM pg_locks l JOIN pg_stat_activity a USING(pid)
                WHERE a.application_name='{tag}' AND l.relation='private_product_links'::regclass
                  AND l.mode='RowExclusiveLock' AND l.granted;
                """), lambda count: count == "1", "Did not acquire the fixture writer lock", timeout=10)
            stack.run("up", "--no-deps", "--no-build", "--force-recreate", "-d", "api")
            wait(lambda: stack.sql(WAITING), lambda n: n == "1", "Migration never waited on the second index", timeout=10)
            observed = time.monotonic()
            self.assertEqual(stack.sql(INDEX_STATUS), "", "Neither index may be visible before transaction commit")
            log = wait(lambda: stack.run("logs", "--no-color", "--no-log-prefix", "api", capture=True),
                       lambda lines: "55P03" in lines and "lock timeout" in lines,
                       "Actual migrator did not report the configured lock timeout", timeout=12)
            self.assertIn("lock timeout", log)
            self.assertEqual(stack.sql(INDEX_STATUS), "", "A failed reverse index must roll back both DDL statements")
            self.assertEqual(stack.sql(f"""SELECT count(*) FROM "__EFMigrationsHistory" WHERE "MigrationId"='{MIGRATION}';"""),
                             "0")
            return time.monotonic() - observed
        finally:
            stack.sql(f"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE application_name='{tag}';")
            proc.wait(timeout=10)

    def verify_paths(self, certificate):
        """Show both bounded exact-key lookups are planner-eligible, without asserting real workload cost."""
        self.assertEqual(self.stack.sql(INDEX_STATUS).splitlines(),
                         ["ix_applicability_part:true:true", "ix_applicability_reverse_link:true:true"])
        plan = self.stack.sql(f"""
            BEGIN; SET LOCAL enable_seqscan=off;
            EXPLAIN (COSTS OFF) SELECT document_id, row_key FROM document_observation_fields
              WHERE projection_version=1 AND field_name='partId' AND source_status='candidate'
              AND normalized IS NOT NULL AND octet_length(normalized)<=1024
              AND normalized COLLATE "C"='SYN-FLANGE';
            EXPLAIN (COSTS OFF) SELECT id FROM private_product_links
              WHERE source_document_id='{certificate}' ORDER BY id;
            ROLLBACK;
        """)
        self.assertIn("ix_applicability_part", plan)
        self.assertIn("ix_applicability_reverse_link", plan)

    def test_additive_indexes_and_older_api_compatibility(self):
        """Migrate a populated S1 schema, prove retry and retain readable proof without a Down migration."""
        admin = self.prepare()
        self.assertEqual(self.stack.sql(INDEX_STATUS), "")
        bom, certificate, before = self.seed(admin)
        self.stack.run("stop", "workbook-worker", "api", prior=self.prior)
        data = self.stack.counts(LEGACY[1:] + OBSERVATIONS)
        migrations = self.stack.sql('SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId";').splitlines()
        waited = self.prove_atomic_lock_timeout()
        self.assertEqual(self.stack.counts(LEGACY[1:] + OBSERVATIONS), data)
        self.base = self.stack.start_api()
        candidate = self.sign_in()
        self.assertEqual(self.stack.sql('SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId";').splitlines(),
                         migrations + [MIGRATION])
        self.verify_paths(certificate)
        row = self.stack.sql(f"""SELECT row_key FROM document_observation_rows WHERE document_id='{bom}'
                                AND locator->>'sheet'='{PRODUCT}' AND locator->>'row'='4';""")
        actual = self.request(candidate, f"/api/documents/{bom}/applicability?" + urlencode({"rowKey": row}))
        recorded, = actual["recordedUses"]
        self.assertEqual(recorded["target"]["documentId"], certificate)
        self.assertEqual(value(self.request, candidate, bom, PRODUCT, "R1")["evidenceCoveragePercent"], 68.98)
        self.base = self.stack.start_api(prior=self.prior)
        older = self.sign_in()
        self.assertEqual({path: self.request(older, path) for path in before}, before)
        self.verify_paths(certificate)
        self.assertEqual(self.stack.counts(LEGACY[1:] + OBSERVATIONS), data)
        self.assertEqual(self.stack.sql(f"""SELECT count(*) FROM "__EFMigrationsHistory" WHERE "MigrationId"='{MIGRATION}';"""),
                         "1")
        print(f"S2 synthetic migration: {len(migrations)}->{len(migrations)+1} migrations; "
              f"writer lock aborted and rolled back after ~{waited:.1f}s from observed wait; "
              "both indexes valid; prior API evidence unchanged.", flush=True)


if __name__ == "__main__":
    unittest.main()
