"""Rehearse exact history and S1 legacy reads before any scoped proof activation."""
from functools import partial
import os
from pathlib import Path
import secrets
import subprocess
from tempfile import TemporaryDirectory
import time
import unittest
from urllib.parse import urlencode
from uuid import UUID, uuid4

from applicability_migration_checks import INDEX_STATUS, assert_index_path, assert_s2_index_shapes, assert_schema, legacy_snapshot, wait
from document_fixtures import form
from origin_vault_coverage_probe import DECLARATION, IDENTITY, decisions, review_row, value
from origin_vault_fixtures import PRODUCT, XLSX, certificates, clean_bom
from origin_vault_recovery_fixture import LEGACY, OBSERVATIONS, ROOT, RecoveryStack, object_digests, prepare_scratch
from workspace_client import REQUEST_HEADER, api_json, call, session

S1 = "993f9ef3fe507d7f13199df88b7891ad0e2f4ff6"
WAITING = """
    SELECT count(*) FROM pg_locks WHERE relation='private_product_links'::regclass
    AND mode='ShareLock' AND NOT granted;
"""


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

    def verify_roles(self, admin):
        """Re-enter distinct authenticated roles and verify anonymous and reader mutation denial."""
        reader = session(self.base, "qa-index-reader", self.reader_password)
        self.assertEqual(self.request(admin, "/api/auth/me")["role"], "admin")
        self.assertEqual(self.request(reader, "/api/auth/me")["role"], "reader")
        self.request(None, "/api/product-lines", status=401)
        self.request(reader, "/api/product-lines", dict(operationId=str(uuid4()), reason="Denied synthetic write",
                     identity=dict(productId="DENIED-P", lineId="DENIED-L", partId="DENIED-PART")), status=403)
        return reader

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

    def seed(self, admin, reader):
        """Populate both index targets as admin, then capture exact legacy evidence read as reader."""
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
        return bom, certificate, evidence["assertions"], {path: self.request(reader, path) for path in routes}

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
            elapsed = time.monotonic() - observed
            self.assertIn("lock timeout", log)
            assert_schema(self, stack, expanded=False)
            return elapsed
        finally:
            stack.sql(f"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE application_name='{tag}';")
            proc.wait(timeout=10)

    def verify_paths(self, certificate):
        """Verify actual single-key plans and a positive ordered multi-key path for the dedicated reverse index."""
        assert_s2_index_shapes(self, self.stack)
        check_path = partial(assert_index_path, self, self.stack)
        check_path("""SELECT document_id,row_key FROM document_observation_fields WHERE projection_version=1
          AND field_name='partId' AND source_status='candidate' AND normalized IS NOT NULL
          AND octet_length(normalized)<=1024 AND normalized COLLATE "C"='SYN-FLANGE'""",
          "document_observation_fields", ("ix_applicability_part",), ("projection_version = 1", "normalized = 'SYN-FLANGE'"))
        table, reverse, absent = "private_product_links", "ix_applicability_reverse_link", str(UUID(int=0))
        selected = check_path(f"SELECT id FROM {table} WHERE source_document_id='{certificate}' ORDER BY id",
                              table, (reverse, "uq_proof_link_exact_parent"), (f"source_document_id = '{certificate}'",))
        check_path(f"SELECT id FROM {table} WHERE source_document_id IN ('{certificate}','{absent}') "
                         "ORDER BY source_document_id,id", table, (reverse,), ("source_document_id = ANY", certificate, absent),
                         ordered=True)
        return selected

    def test_additive_indexes_and_older_api_compatibility(self):
        """Retry a blocked migration, then re-enter S1 only on the unactivated synthetic legacy fixture."""
        admin = self.prepare()
        assert_schema(self, self.stack, expanded=False)
        self.reader_password = secrets.token_urlsafe(30)
        self.request(admin, "/api/users", dict(username="qa-index-reader", password=self.reader_password,
                     displayName="Synthetic index reader", role="reader"), status=201)
        bom, certificate, pins, before = self.seed(admin, self.verify_roles(admin))
        self.stack.run("stop", "workbook-worker", "api", prior=self.prior)
        tables = LEGACY[1:] + OBSERVATIONS
        data = legacy_snapshot(self.stack, tables, expanded=False)
        protected = self.stack.expected_objects()
        self.assertEqual(len(protected), 2)
        self.assertEqual(object_digests(self.stack.bucket("snapshot")), protected)
        waited = self.prove_atomic_lock_timeout()
        self.assertEqual(legacy_snapshot(self.stack, tables, expanded=False), data)
        self.base = self.stack.start_api()
        candidate = self.verify_roles(self.sign_in())
        reverse_plan = self.verify_paths(certificate)
        row = self.stack.sql(f"""SELECT row_key FROM document_observation_rows WHERE document_id='{bom}'
                                AND locator->>'sheet'='{PRODUCT}' AND locator->>'row'='4';""")
        actual = self.request(candidate, f"/api/documents/{bom}/applicability?" + urlencode({"rowKey": row}))
        recorded, = actual["recordedUses"]
        target = recorded["target"]
        self.assertEqual((target["documentId"], target["locator"]["sheet"], target["locator"]["row"]),
                         (certificate, "Synthetic declaration", 2))
        self.assertCountEqual(recorded["sourceAssertions"], pins)
        self.assertEqual(value(self.request, candidate, bom, PRODUCT, "R1")["evidenceCoveragePercent"], 68.98)
        # Fail before S1 starts if any scope, switch, case action, binding or renewal has been written.
        assert_schema(self, self.stack, expanded=True)
        self.assertEqual(legacy_snapshot(self.stack, tables, expanded=True), data)
        self.assertEqual(object_digests(self.stack.bucket("snapshot")), protected)
        self.base = self.stack.start_api(prior=self.prior)
        older = self.verify_roles(self.sign_in())
        self.assertEqual({path: self.request(older, path) for path in before}, before)
        self.assertEqual(value(self.request, older, bom, PRODUCT, "R1")["evidenceCoveragePercent"], 68.98)
        assert_s2_index_shapes(self, self.stack)
        assert_schema(self, self.stack, expanded=True)
        self.assertEqual(legacy_snapshot(self.stack, tables, expanded=True), data)
        self.assertEqual(object_digests(self.stack.bucket("snapshot")), protected)
        print("Pre-activation synthetic migration: exact S1 history 10->14; "
              f"writer lock rolled back after ~{waited:.1f}s; single-key reverse plan {reverse_plan}; "
              "indexes valid; roles and legacy evidence unchanged. Not a scoped rollback.", flush=True)


if __name__ == "__main__":
    unittest.main()
