"""Verify the private unpaginated document summary in a disposable real API and PostgreSQL."""
from collections import Counter
import unittest
from urllib.parse import urlencode
from uuid import UUID, uuid4

from document_fixtures import form
from observation_test_environment import configure
from origin_vault_baseline import bootstrap_reader
import test_document_api as stack
from workspace_client import api_json

ROUTE = "/api/workspace/automation-summary"
ZERO = dict(totalDocuments=0, availableDocuments=0, partialDocuments=0, pendingDocuments=0,
            unavailableDocuments=0, unclassifiedDocuments=0)


class WorkspaceAutomationSummary(unittest.TestCase):
    """Run one ordered scenario so the empty and populated snapshots refer to the same isolated workspace."""

    @classmethod
    def setUpClass(cls):
        """Start API and PostgreSQL only; no worker may race the explicitly constructed durable states."""
        configure()
        cls.addClassCleanup(stack.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
        stack.compose("up", "--build", "-d", "--wait", "api")
        stack.DocumentsAPI.ready()
        cls.base, cls.admin = stack.DocumentsAPI.base, stack.DocumentsAPI.cookie
        cls.reader = bootstrap_reader()

    def test_authorized_full_summary_and_immutable_durable_states(self):
        """Count admitted receipts once, regardless of pagination, replay, history or reading state."""
        status, headers, problem = api_json(self.base, ROUTE, marked=False)
        self.assertEqual((status, headers.get("Cache-Control"), problem["code"]),
                         (401, "no-store", "authentication_required"))
        self.assert_summary(self.reader, ZERO)
        self.assert_summary(self.admin, ZERO)

        first_key = str(uuid4())
        ids = [self.admit(index, first_key if index == 0 else str(uuid4())) for index in range(35)]
        self.assertEqual(self.admit(0, first_key), ids[0])
        status, _, observation = api_json(self.base, f"/api/documents/{ids[0]}/observations", cookie=self.reader)
        self.assertEqual(status, 200)
        self.seed_durable_statuses(ids, observation["projectionVersion"])

        frozen = self.fingerprint()
        expected = dict(totalDocuments=35, availableDocuments=1, partialDocuments=1, pendingDocuments=30,
                        unavailableDocuments=2, unclassifiedDocuments=1)
        self.assert_summary(self.reader, expected)
        self.assert_summary(self.admin, expected)
        status, _, _ = api_json(self.base, ROUTE, {}, self.admin, method="POST")
        self.assertEqual(status, 405)
        self.assertEqual(self.by_directory_status(), {
            "available": 1, "partial": 1, "unclassified": 1, "unavailable": 2, "queued": 1,
            "processing": 1, "awaiting_projection": 2, "awaiting_reading": 26,
        })
        self.assertEqual(self.fingerprint(), frozen)

    def admit(self, index, key):
        """Upload a distinct accepted original over HTTP, or intentionally replay its operation key."""
        csv = f"Part,Qty,Unit\r\nSYN-KPI-{index:02d},2,EA\r\n".encode()
        body, typ = form([("file", f"kpi-{index}.csv", "text/csv", csv)])
        status, _, receipt = stack.DocumentsAPI.http("/api/documents", body, {"Content-Type": typ, "Idempotency-Key": key})
        self.assertEqual(status, 202)
        return str(UUID(receipt["id"]))

    def assert_summary(self, cookie, expected):
        """Check exact payload and privacy, rather than rendering a synthetic page counter."""
        status, headers, summary = api_json(self.base, ROUTE, cookie=cookie, marked=False)
        self.assertEqual((status, headers.get("Cache-Control")), (200, "no-store"))
        self.assertEqual(summary, expected)
        self.assertEqual(summary["totalDocuments"], sum(v for k, v in summary.items() if k != "totalDocuments"))

    def by_directory_status(self):
        """Independently enumerate every small directory page as the reader and count its actual current states."""
        counts, cursor = Counter(), None
        while True:
            query = dict(limit=7)
            if cursor:
                query["cursor"] = cursor
            status, _, page = api_json(self.base, "/api/workspace/evidence/documents?" + urlencode(query), cookie=self.reader)
            self.assertEqual(status, 200)
            counts.update(item["status"] for item in page["items"])
            cursor = page["nextCursor"]
            if not cursor:
                return counts

    @staticmethod
    def seed_durable_statuses(ids, version):
        """Create synthetic durable cases with valid ledger constraints, including two runs of a single receipt."""
        active, other = int(version), int(version) + 3
        completed = ",".join(f"'{ids[i]}'" for i in (0, 1, 2, 4, 5, 6, 7, 9))
        stack.sql(f"""
            UPDATE document_jobs SET "State"='Completed', "ResultJson"='{{}}' WHERE "Id" IN ({completed});
            UPDATE document_jobs SET "State"='Failed', "FailureCode"='workbook_unreadable' WHERE "Id"='{ids[3]}';
            UPDATE document_jobs SET "State"='Processing', "Attempt"=1, "LeaseToken"='{uuid4()}',
                "LeaseUntil"=now()+interval '1 hour' WHERE "Id"='{ids[8]}';
            INSERT INTO document_observation_runs
                (document_id,projection_version,queue_state,outcome,terminal_at,lease_token,lease_until)
            VALUES
                ('{ids[0]}',{active},'terminal','partial',now(),NULL,NULL),
                ('{ids[1]}',{active},'terminal','available',now(),NULL,NULL),
                ('{ids[1]}',{other},'terminal','unavailable',now(),NULL,NULL),
                ('{ids[4]}',{active},'terminal','unavailable',now(),NULL,NULL),
                ('{ids[5]}',{active},'terminal','unclassified',now(),NULL,NULL),
                ('{ids[6]}',{active},'queued',NULL,NULL,NULL,NULL),
                ('{ids[7]}',{active},'processing',NULL,NULL,'{uuid4()}',now()+interval '1 hour'),
                ('{ids[9]}',{other},'terminal','available',now(),NULL,NULL);
            INSERT INTO document_observation_rows
                (document_id,projection_version,row_key,ordinal,kind,locator,issues)
            VALUES ('{ids[1]}',{active},'csv/2',1,'source_row','{{"kind":"csvCell","row":2}}','[]'),
                   ('{ids[1]}',{active},'csv/3',2,'source_row','{{"kind":"csvCell","row":3}}','[]');
        """)

    @staticmethod
    def fingerprint():
        """Prove both reads and an unregistered write route leave the actual synthetic ledgers byte-identical."""
        return stack.sql("""
            SELECT md5(jsonb_build_array(
                (SELECT jsonb_agg(to_jsonb(d) ORDER BY d."Id") FROM document_jobs d),
                (SELECT jsonb_agg(to_jsonb(r) ORDER BY r.document_id,r.projection_version) FROM document_observation_runs r),
                (SELECT jsonb_agg(to_jsonb(r) ORDER BY r.document_id,r.projection_version,r.ordinal)
                 FROM document_observation_rows r)
            )::text);
        """)


if __name__ == "__main__":
    unittest.main()
