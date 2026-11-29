"""Verify public fixture accounts and native readers in a disposable provider-free workspace."""
import json
import os
import subprocess
import time
import unittest
import uuid
from pathlib import Path

from document_fixtures import form
from origin_vault_fixtures import XLSX, clean_bom
from test_local_pdf_worker import synthetic_pdf
from workspace_client import REQUEST_HEADER, api_json, call, session

ROOT = Path(__file__).resolve().parents[2]


class PublicDemo(unittest.TestCase):
    def reading(self, url, cookie, name, media, data):
        """Submit invented bytes without an OCR flag and return the durable first-attempt reading."""
        body, mime = form([("file", name, media, data)])
        status, headers, _ = call(url, "/api/documents", body, {
            **REQUEST_HEADER, "Cookie": cookie, "Content-Type": mime, "Idempotency-Key": str(uuid.uuid4())})
        self.assertEqual(status, 202)
        receipt = headers["Location"]
        deadline = time.monotonic() + 60
        while True:
            status, _, state = api_json(url, receipt, cookie=cookie)
            self.assertEqual(status, 200)
            self.assertNotEqual(state["state"], "Failed")
            if state["state"] == "Completed":
                break
            self.assertLess(time.monotonic(), deadline, "Native reading did not finish")
            time.sleep(.2)
        self.assertEqual(state["attempt"], 1)
        self.assertEqual(api_json(url, receipt + "/index-status", cookie=cookie)[2]["state"], "NotApplicable")
        status, _, result = api_json(url, receipt + "/result", cookie=cookie)
        self.assertEqual(status, 200)
        return result

    def test_clean_clone_accounts(self):
        """Build an isolated fixture project, sign in through web, and check that reader rights stay limited."""
        project = "spurs-demo-test-" + uuid.uuid4().hex[:12]
        env = {k: v for k, v in os.environ.items() if not k.upper().startswith(
            ("COMPOSE_", "SPUR_", "AUTH__", "POSTGRES_", "LOCAL_DEMO_", "RESERVE_FIXTURE_CSV"))}
        env.update(COMPOSE_DISABLE_ENV_FILE="1", LOCAL_DEMO_PORT="0")
        cmd = ["docker", "compose", "-p", project, "-f", "compose.demo.yaml"]
        if subnet := env.get("SPURS_TEST_SUBNET"):
            env["SPURS_SUBNET"] = subnet
            cmd.extend(["-f", "compose.subnet.yaml"])

        def compose(*args, capture=False):
            """Run args against only this randomly named project; capture stdout when requested."""
            return subprocess.run([*cmd, *args], cwd=ROOT, env=env, check=True, text=True,
                                  stdout=subprocess.PIPE if capture else None).stdout

        cfg = json.loads(compose("config", "--format", "json", capture=True))
        self.assertEqual(cfg["name"], project)
        self.assertEqual(set(cfg["volumes"]), {"demo-originals", "demo-database"})
        for vol in cfg["volumes"].values():
            self.assertTrue(vol["name"].startswith(project + "_"))
        self.assertEqual(set(cfg["services"]),
                         {"web", "api", "postgres", "workbook-worker", "pdf-worker"})
        self.assertTrue(cfg["networks"]["local-reading"]["internal"])
        for reader in ("workbook-worker", "pdf-worker"):
            self.assertEqual(set(cfg["services"][reader]["networks"]), {"local-reading"})
        for name, settings in cfg["services"].items():
            ports = settings.get("ports", [])
            self.assertEqual([p["host_ip"] for p in ports], ["127.0.0.1"] if name == "web" else [])
            self.assertFalse(any("spur" in k.lower() for k in settings.get("environment", {})))

        self.addCleanup(compose, "down", "-v", "--rmi", "local")
        compose("up", "--build", "-d", "--wait", "--wait-timeout", "150")
        url = "http://" + compose("port", "web", "8080", capture=True).strip()
        languages = compose("exec", "-T", "pdf-worker", "tesseract", "--list-langs", capture=True).splitlines()
        self.assertTrue({"eng", "fra", "spa"} <= set(languages))
        for username, password, role, list_status in [
                ("demo.admin", "LocalDemo-Admin-2026", "admin", 200),
                ("demo.lector", "LocalDemo-Reader-2026", "reader", 403)]:
            with self.subTest(role=role):
                cookie = session(url, username, password)
                status, _, user = api_json(url, "/api/auth/me", cookie=cookie)
                self.assertEqual((status, user["role"]), (200, role))
                self.assertEqual(api_json(url, "/api/users", cookie=cookie)[0], list_status)
                if role == "admin":
                    workbook = self.reading(url, cookie, "invented-bom.xlsx", XLSX, clean_bom())
                    self.assertEqual(workbook["readerVersion"], "workbook/1")
                    self.assertEqual(len(workbook["workbook"]["sheets"]), 2)
                    scanned = self.reading(url, cookie, "invented-scan.pdf", "application/pdf", synthetic_pdf())
                    self.assertEqual(scanned["readerVersion"], "local-pdf/1:tesseract")
                    self.assertTrue(any(f["locator"] == {"kind": "page", "page": 2} and
                                        f["text"] == "SCANNED SECOND PAGE" and f["words"] for f in scanned["fragments"]))
                    fixture = ROOT / "backend/Testing/HackthonSpurs.Reader.Fixture/worker-demo.csv"
                    csv = self.reading(url, cookie, "invented.csv", "text/csv", fixture.read_bytes())
                    self.assertEqual(csv["readerVersion"], "native-csv/1")
                    self.assertTrue(any(f["locator"] == {"kind": "csvCell", "row": 2, "column": 1} and
                                        f["text"] == "DEMO-ONLY-014" for f in csv["fragments"]))


if __name__ == "__main__":
    unittest.main()
