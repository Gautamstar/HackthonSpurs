"""Restore PostgreSQL and the protected originals independently into a fresh synthetic target."""
import os
from pathlib import Path
import secrets
import subprocess
from tempfile import TemporaryDirectory
import time
import unittest
from uuid import UUID, uuid4

from document_fixtures import form
from origin_vault_recovery_fixture import LEGACY, OBSERVATIONS, ROOT, RecoveryStack, object_digests, prepare_scratch
from product_proof_fixture import workbook
from workspace_client import REQUEST_HEADER, api_json, call, session

BASELINE = "fe033524a68dceeb03577f570dce3c2ec7a0bf98"


class ProtectedRecovery(unittest.TestCase):
    def setup_stacks(self):
        """Prepare two unique projects and compile the prior sources chosen from this repository."""
        local = ROOT / ".local"
        local.mkdir(exist_ok=True)
        temporary = TemporaryDirectory(prefix="origin-vault-recovery-", dir=local)
        self.addCleanup(temporary.cleanup)
        self.scratch = Path(temporary.name)
        prior = os.environ.get("ORIGIN_VAULT_RECOVERY_BASELINE", BASELINE)
        prior = subprocess.check_output(["git", "rev-parse", "--verify", "--end-of-options", prior + "^{commit}"],
                                        cwd=ROOT, text=True).strip()
        subprocess.run(["git", "merge-base", "--is-ancestor", prior, "HEAD"], cwd=ROOT, check=True)
        self.prior = prepare_scratch(self.scratch, prior)
        self.password = secrets.token_urlsafe(32)
        self.src = RecoveryStack(self.scratch, self.password, os.environ.get("RECOVERY_SOURCE_SUBNET"))
        self.dst = RecoveryStack(self.scratch, self.password, os.environ.get("RECOVERY_TARGET_SUBNET"))
        for stack in (self.src, self.dst):
            self.addCleanup(stack.run, "down", "-v", "--remove-orphans", "--rmi", "local")

    def sign_in(self, base):
        """Wait for migrations at base and establish a new authorized synthetic session."""
        until = time.monotonic() + 60
        while time.monotonic() < until:
            try:
                if api_json(base, "/api/auth/me")[0] == 401:
                    return session(base, "qa-restore", self.password)
            except (ValueError, OSError):
                time.sleep(.5)
                continue
            time.sleep(.5)
        self.fail("Disposable API did not become ready")

    def upload(self, base, cookie, name, media, data):
        """Admit the synthetic data to protected object storage and return its receipt path."""
        payload, content_type = form([("file", name, media, data)])
        response = call(base, "/api/documents", payload, {
            **REQUEST_HEADER, "Cookie": cookie, "Content-Type": content_type, "Idempotency-Key": str(uuid4())})
        self.assertEqual(response[0], 202)
        path = "/api/documents/" + str(UUID(response[2]["id"]))
        self.assertEqual(path, response[1]["Location"])
        return path

    def get(self, base, cookie, path, status=200):
        """Read path with a test identity and require the expected HTTP status."""
        actual, _, result = api_json(base, path, cookie=cookie)
        self.assertEqual(actual, status)
        return result

    def await_state(self, base, cookie, path, state):
        """Poll only the named synthetic receipt at base for state and a bounded deadline."""
        until = time.monotonic() + 90
        while time.monotonic() < until:
            actual = self.get(base, cookie, path)["state"]
            if actual == state:
                return
            self.assertNotEqual(actual, "Failed")
            time.sleep(.5)
        self.fail("Expected synthetic receipt state not reached")

    def await_observations(self, stack, count):
        """Wait for count distinct terminal projection runs in the isolated database."""
        expected = str(count)
        until = time.monotonic() + 90
        while time.monotonic() < until:
            if stack.sql("SELECT count(*) FROM document_observation_runs WHERE queue_state='terminal';") == expected:
                return
            time.sleep(.5)
        self.fail("Expected terminal projections were not published")

    def review(self, base, cookie, path):
        """Accept then correct one synthetic cited field, preserving both history and original."""
        items = self.get(base, cookie, path + "/reviews")["items"]
        assertion, = [item for item in items if item["source"]["field"] == "suggestedHs"]
        details = path + "/reviews/" + assertion["assertionId"]
        for version, action in enumerate(("accept", "correct")):
            decision = dict(operationId=str(uuid4()), expectedVersion=version, action=action)
            if version:
                decision.update(correctedValue="7326.90", reason="Synthetic prior-revision correction")
            self.assertEqual(api_json(base, details + "/decisions", decision, cookie)[0], 200)
        record = self.get(base, cookie, details)
        self.assertEqual((record["version"], len(record["history"]), record["source"]["rawValue"]), (2, 2, "7318.15"))
        return details, record

    def test_recover_sql_and_protected_originals_then_read_with_prior_api(self):
        """Upgrade populated prior source, restore paired backups, and prove compatible non-destructive rollback."""
        started = time.monotonic()
        self.setup_stacks()
        self.src.start_storage()
        base = self.src.start_api("workbook-worker", prior=self.prior)
        admin = self.sign_in(base)
        self.assertEqual(self.src.sql("SELECT to_regclass('document_observation_runs') IS NULL;"), "t")
        _, media, book, _ = workbook("7318.15")
        old = self.upload(base, admin, "invented-reviewed.xlsx", media, book)
        self.await_state(base, admin, old, "Completed")
        detail, review = self.review(base, admin, old)
        reading = self.get(base, admin, old + "/result")
        self.get(base, admin, old + "/original", status=404)
        self.src.run("stop", "workbook-worker", "api", prior=self.prior)
        legacy = self.src.counts(LEGACY[1:])
        migrations = int(self.src.sql('SELECT count(*) FROM "__EFMigrationsHistory";'))

        base = self.src.start_api("workbook-worker")
        admin = self.sign_in(base)
        self.assertGreater(int(self.src.sql('SELECT count(*) FROM "__EFMigrationsHistory";')), migrations)
        self.await_observations(self.src, 1)
        self.assertEqual(self.src.counts(LEGACY[1:]), legacy)
        self.src.run("stop", "workbook-worker")
        pending = self.upload(base, admin, "invented-pending.csv", "text/csv", b"Part,Qty\r\nRESTORED-ONLY,2\r\n")
        self.await_state(base, admin, pending, "Queued")
        self.src.run("stop", "api")
        # Quiesced source has a single paired checkpoint. No origin worker can race either snapshot.
        captured = self.src.counts(LEGACY + OBSERVATIONS)
        self.assertTrue(all(int(captured[t].split(":")[0]) > 0 for t in OBSERVATIONS))
        sql_archive = self.scratch / "database.dump"
        objects_archive = self.scratch / "originals.json"
        self.src.backup(sql_archive)
        objects_archive.write_text(self.src.bucket("snapshot"), encoding="utf-8")
        original_bytes = objects_archive.read_text(encoding="utf-8")
        self.assertEqual(object_digests(original_bytes), self.src.expected_objects())

        self.dst.start_storage()
        self.assertEqual(self.dst.sql("SELECT to_regclass('document_jobs') IS NULL;"), "t")
        self.assertEqual(self.dst.bucket("snapshot"), "{}")
        restored_at = time.monotonic()
        self.dst.restore(sql_archive)
        self.dst.bucket("restore", original_bytes)
        self.assertTrue(self.dst.bucket("snapshot") == original_bytes, "Recovered original bytes differ")
        self.assertEqual(self.dst.expected_objects(), object_digests(original_bytes))
        self.assertEqual(self.dst.counts(LEGACY + OBSERVATIONS), captured)
        version = "SELECT current_setting('server_version'), extversion FROM pg_extension WHERE extname='vector';"
        pg_vector = self.dst.sql(version)
        self.assertEqual(pg_vector, self.src.sql(version))
        self.assertTrue(pg_vector)
        restore_seconds = time.monotonic() - restored_at

        older = self.dst.start_api(prior=self.prior)
        old_admin = self.sign_in(older)
        self.assertEqual(self.get(older, old_admin, old + "/result"), reading)
        self.assertEqual(self.get(older, old_admin, detail), review)
        self.get(older, old_admin, old + "/original", status=404)
        self.assertEqual(self.dst.counts(LEGACY + OBSERVATIONS), captured)

        current = self.dst.start_api("workbook-worker")
        current_admin = self.sign_in(current)
        self.await_state(current, current_admin, pending, "Completed")
        self.await_observations(self.dst, 2)
        after = self.get(current, current_admin, pending + "/result")
        self.assertEqual(after["readerVersion"], "native-csv/1")
        self.assertTrue(any(f["text"] == "RESTORED-ONLY" for f in after["fragments"]))
        checkpoint = self.dst.counts(LEGACY + OBSERVATIONS)
        self.dst.run("restart", "api", "workbook-worker")
        self.sign_in(self.dst.api_url())
        self.await_observations(self.dst, 2)
        self.assertEqual(self.dst.counts(LEGACY + OBSERVATIONS), checkpoint)
        self.assertEqual(self.src.counts(LEGACY + OBSERVATIONS), captured)
        self.assertTrue(self.src.bucket("snapshot") == original_bytes, "Source objects changed")
        print(f"Synthetic recovery: two originals, {migrations} prior migrations, PostgreSQL/pgvector {pg_vector}, "
              f"restore {restore_seconds:.1f}s, total {time.monotonic() - started:.1f}s", flush=True)


if __name__ == "__main__":
    unittest.main()
