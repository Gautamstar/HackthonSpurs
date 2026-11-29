"""Exercise the restored authenticated PR24 routes on disposable Postgres without cloud credentials."""
import json
import os
import unittest
import urllib.request
import uuid

import test_document_api as api
from workspace_client import PASSWORD, api_json, call, session


class ReceiptTools(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start only this test's API, database and native worker and arrange isolated teardown."""
        api.ENV["COMPOSE_FILE"] = os.pathsep.join(["compose.yaml", "tests/integration/compose.test-base.yaml"])
        cls.addClassCleanup(api.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
        api.compose("up", "--build", "-d", "--wait")
        api.DocumentsAPI.ready()

    def test_scopes_and_verified_original(self):
        """A reader can download an admitted local original, not administer buckets or classify evidence."""
        base, admin = api.DocumentsAPI.base, api.DocumentsAPI.cookie
        name = "reader-" + uuid.uuid4().hex[:8]
        self.assertEqual(api_json(base, "/api/users", dict(username=name, password=PASSWORD, role="reader", displayName=name), admin)[0], 201)
        cookie = session(base, name)
        for path in ("/api/storage/health", "/api/storage/objects"):
            self.assertEqual(call(base, path)[0], 401)
            self.assertEqual(call(base, path, headers={"Cookie": cookie})[0], 403)
            self.assertFalse(api.DocumentsAPI.http(path)[2]["configured"])
        hs = "/api/hs-codes/suggest"
        self.assertEqual(api_json(base, hs, {"productId": "demo"}, cookie)[0], 403)
        response = api_json(base, hs, {"productId": "demo"}, admin)
        self.assertEqual((response[0], response[2]["code"]), (503, "hs_chat_not_configured"))
        body, mime = api.form([("file", "invented.csv", "text/csv", api.CSV)])
        code, _, receipt = api.DocumentsAPI.http("/api/documents", body, {"Content-Type": mime, "Idempotency-Key": str(uuid.uuid4())})
        self.assertEqual(code, 202)
        ident = uuid.UUID(receipt["id"])
        url = base + f"/api/documents/{ident}/original"
        self.assertEqual(call(base, url.removeprefix(base))[0], 401)
        with urllib.request.urlopen(urllib.request.Request(url, headers={"Cookie": cookie}), timeout=10) as result:
            self.assertEqual(result.read(), api.CSV)
            self.assertTrue(result.headers["Content-Disposition"].startswith("attachment;"))
            self.assertIn("no-store", result.headers["Cache-Control"])
        api.sql(f"""UPDATE document_jobs SET "Sha256" = '{"0" * 64}' WHERE "Id" = '{ident}'""")
        self.assertEqual(call(base, url.removeprefix(base), headers={"Cookie": cookie})[0], 503)


if __name__ == "__main__":
    unittest.main(verbosity=2)
