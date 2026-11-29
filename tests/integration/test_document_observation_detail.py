"""Exercise private, version-bound, read-only observation drilldown on the local API and real PostgreSQL."""
import time
import unittest
from urllib.parse import urlencode
from uuid import UUID, uuid4

from origin_vault_baseline import admit, bootstrap_reader, configure, request, stack
from origin_vault_fixtures import XLSX, clean_bom


class DocumentObservationDetail(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start only synthetic services; record the unprocessed receipt before enabling a local worker."""
        configure()
        cls.addClassCleanup(stack.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
        stack.compose("up", "--build", "-d", "--wait", "--wait-timeout", "180", "api")
        stack.DocumentsAPI.ready()
        cls.reader = bootstrap_reader()
        cls.doc = str(UUID(admit("synthetic.xlsx", XLSX, clean_bom(), cls.reader)))
        cls.path = f"/api/documents/{cls.doc}/observations"
        cls.queued = request(cls.reader, cls.path)
        cls.queued_runs = stack.sql("SELECT count(*) FROM document_observation_runs;")
        stack.compose("up", "--build", "-d", "--wait", "--wait-timeout", "180", "workbook-worker")
        for _ in range(120):
            if stack.sql("SELECT count(*) FROM document_observation_runs WHERE queue_state='terminal';").strip() == "1":
                return
            time.sleep(.5)
        raise AssertionError("Projection did not become available")

    def test_pending_is_not_empty_success(self):
        """Regular read of a queued receipt exposes both states, without queuing a projection."""
        self.assertEqual((self.queued["readingState"], self.queued["status"]), ("Queued", "awaiting_reading"))
        self.assertEqual((self.queued["items"], self.queued_runs.strip()), ([], "0"))

    def test_inspect_each_row_and_return_to_its_cited_fields(self):
        """Read all physical rows in order, then reopen an exact source without an admin decision."""
        cursor = None
        items = []
        seen = set()
        while True:
            query = {"limit": 2}
            if cursor:
                query["cursor"] = cursor
            result = request(self.reader, self.path + "?" + urlencode(query))
            self.assertEqual((result["documentId"], result["readingState"], result["status"]),
                             (self.doc, "Completed", "available"))
            self.assertTrue(result["originalDownloadAllowed"])
            self.assertEqual(len(result["sourceFingerprint"]), 64)
            items.extend(result["items"])
            cursor = result.get("nextCursor")
            if not cursor:
                break
            self.assertNotIn(cursor, seen)
            seen.add(cursor)
        self.assertEqual(len(items), result["rowCount"])
        self.assertEqual(len(set(r["rowKey"] for r in items)), len(items))
        self.assertEqual(sum(len(r["fields"]) for r in items), result["fieldCount"])
        match, = [r for r in items if r["kind"] == "material" and r["locator"]["row"] == 4
                  and r["locator"]["sheet"] == "SYNTH-ROTOR-01"]
        found = request(self.reader, self.path + "?" + urlencode({"rowKey": match["rowKey"], "projectionVersion": 1}))
        self.assertEqual(found["items"], [match])
        self.assertIsNone(found.get("nextCursor"))
        unit, = [f for f in match["fields"] if f["field"] == "unitCost"]
        self.assertTrue(any(e["locator"]["range"] == "F4" for e in unit["evidence"]))
        self.assertEqual(stack.sql("SELECT count(*) FROM candidate_review_decisions;").strip(), "0")

    def test_bad_scope_missing_row_and_private_boundary(self):
        """Do not apply another receipt's cursor, turn a missing row into a list, or serve anonymous requests."""
        request(None, self.path, status=401)
        self.assertEqual(request(self.reader, self.path + "?rowKey=missing", status=404)["code"], "observation_row_not_found")
        self.assertEqual(request(self.reader, self.path + "?projectionVersion=2", status=409)["code"], "observation_version_changed")
        for query in ("limit=0", "limit=26", "cursor=BAD", "rowKey=", "limit=1&limit=1", "q=ignored"):
            with self.subTest(query=query):
                request(self.reader, self.path + "?" + query, status=400)
        cursor = request(self.reader, self.path + "?limit=1")["nextCursor"]
        request(self.reader, f"/api/documents/{uuid4()}/observations?cursor=" + cursor, status=400)
        request(self.reader, self.path + "?rowKey=x&cursor=" + cursor, status=400)
        request(self.reader, f"/api/documents/{uuid4()}/observations", status=404)


if __name__ == "__main__":
    unittest.main(verbosity=2)
