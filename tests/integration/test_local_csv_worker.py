"""Verify default private CSV reading without the synthetic HTTP reader or any OCR provider."""
import unittest
import uuid

from document_fixtures import form
from observation_test_environment import configure, wait_for, wait_for_reading
import test_document_api as stack

FIXTURE = (stack.ROOT / "backend/Testing/HackthonSpurs.Reader.Fixture/worker-demo.csv").read_bytes()


def admit(data, key=None):
    """Send deliberately synthetic CSV bytes and return the receipt after admission."""
    body, content_type = form([("file", "invented.csv", "text/csv", data)])
    status, _, receipt = stack.DocumentsAPI.http("/api/documents", body, {
        "Content-Type": content_type, "Idempotency-Key": key or str(uuid.uuid4()),
    })
    assert status == 202, (status, receipt)
    return uuid.UUID(receipt["id"])


class LocalCsvWorker(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start the routine API and local tabular worker without the fixture-reader profile."""
        configure()
        cls.addClassCleanup(stack.compose, "down", "-v", "--rmi", "local")
        stack.compose("up", "--build", "-d", "--wait", "api", "workbook-worker")
        stack.DocumentsAPI.ready()
        self_services = stack.compose("ps", "--services", capture=True).split()
        assert set(self_services) == {"api", "postgres", "workbook-worker"}, self_services

    def result(self, receipt):
        """Read a technical result of the chosen native receipt and reject any semantic index publication."""
        wait_for_reading(receipt)
        status, _, payload = stack.DocumentsAPI.http(f"/api/documents/{receipt}/result")
        self.assertEqual(status, 200)
        self.assertEqual(payload["readerVersion"], "native-csv/1")
        self.assertEqual(payload["warnings"], [])
        self.assertEqual(stack.DocumentsAPI.http(f"/api/documents/{receipt}/index-status")[2]["state"], "NotApplicable")
        return payload

    def test_default_can_read_arbitrary_and_known_fixture_csv(self):
        """Read a non-hashed file and the known fixture locally, preserving source coordinates."""
        source = '\ufeffPart,Description,,Qty\r\n"P,7","line 1\r\nline ""2""",,=2+2\r\n'
        key = str(uuid.uuid4())
        receipt = admit(source.encode("utf-8"), key)
        result = self.result(receipt)
        self.assertEqual(admit(source.encode("utf-8"), key), receipt)
        self.assertEqual(result["csv"], {"rowCount": 2, "blankCells": [
            {"kind": "csvCell", "row": 1, "column": 3}, {"kind": "csvCell", "row": 2, "column": 3}]})
        cells = {(f["locator"]["row"], f["locator"]["column"]): f["text"] for f in result["fragments"]}
        self.assertEqual(cells, {(1, 1): "Part", (1, 2): "Description", (1, 4): "Qty",
                                 (2, 1): "P,7", (2, 2): 'line 1\r\nline "2"', (2, 4): "=2+2"})
        published = self.result(admit(FIXTURE))
        self.assertEqual([(f["locator"]["row"], f["locator"]["column"], f["text"]) for f in published["fragments"]],
                         [(1, 1, "part"), (1, 2, "source"), (2, 1, "DEMO-ONLY-014"), (2, 2, "synthetic fixture")])

    def test_budget_violation_fails_without_partial_publication(self):
        """An admitted document over the local structural budget fails explicitly instead of staying queued."""
        receipt = admit(b"," * 5000)
        def failed():
            """Return the receipt only after the first terminal reading failure."""
            state = stack.DocumentsAPI.http(f"/api/documents/{receipt}")[2]
            return state if state["state"] == "Failed" else None

        state = wait_for(failed)
        self.assertEqual((state["failureCode"], state["attempt"]), ("csv_over_budget", 1))
        self.assertEqual(stack.DocumentsAPI.http(f"/api/documents/{receipt}/result")[0], 409)
        self.assertEqual(stack.sql(f"""
            SELECT count(*) FROM document_observation_runs WHERE document_id = '{receipt}';
            """), "0")


if __name__ == "__main__":
    unittest.main(verbosity=2)
