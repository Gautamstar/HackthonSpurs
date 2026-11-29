"""Verify durable, receipt-scoped review against isolated PostgreSQL and the real API."""
from concurrent.futures import ThreadPoolExecutor
import json
import os
import unittest
import uuid

import test_document_api as api
from candidate_review_audit import decision, verify_history
from printed_fixtures import office
from test_document_worker import wait_state
from workspace_client import PASSWORD, api_json, call, session

TEXT = "Unit cost: 12.50 CAD\nOrigine : Inconnu\nHS: 7318.15; HS: 7326.90\nPart: P-17\nPart: P-17"
ROWS = """<row r="1"><c r="A1" t="inlineStr"><is><t>Part</t></is></c>
<c r="B1" t="inlineStr"><is><t>Unit cost</t></is></c>
<c r="C1" t="inlineStr"><is><t>Currency</t></is></c></row>
<row r="2"><c r="A2" t="inlineStr"><is><t>P-22</t></is></c>
<c r="B2"><v>12.50</v></c><c r="C2" t="inlineStr"><is><t>CAD</t></is></c></row>"""


class CandidateReview(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start only isolated Compose services and local workbook extraction."""
        api.ENV["COMPOSE_FILE"] = os.pathsep.join(["compose.yaml", "tests/integration/compose.test-base.yaml"])
        cls.addClassCleanup(api.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
        api.compose("up", "--build", "-d", "--wait")
        api.DocumentsAPI.ready()

    def request(self, path, data=None, *, cookie=None, marked=True):
        """Call path with the current admin unless cookie is supplied; data selects POST."""
        return api_json(api.DocumentsAPI.base, path, data, cookie or api.DocumentsAPI.cookie, marked=marked)

    def new_doc(self, data=api.CSV, media="text/csv"):
        """Upload invented bytes to the configured isolated workspace."""
        body, mime = api.form([("file", "demo", media, data)])
        status, _, row = api.DocumentsAPI.http("/api/documents", body, {
            "Idempotency-Key": str(uuid.uuid4()), "Content-Type": mime})
        self.assertEqual(status, 202, row)
        return "/api/documents/" + row["id"]

    def published_ocr(self):
        """Persist a synthetic provider result without starting a provider or calling OCR."""
        path = self.new_doc()
        key = path.rsplit("/", 1)[1]
        result = dict(documentId=key, version="1", readerVersion="spur/1:offline-review",
                      fragments=[dict(method="ocr", locator=dict(kind="page", page=2), text=TEXT)], warnings=[])
        api.sql(f"""UPDATE document_jobs SET "State"='Completed', "Attempt"=1,
          "ResultJson"=$fixture${json.dumps(result)}$fixture$ WHERE "Id"='{key}';""")
        return path

    def target(self, path, field="unitCost"):
        """Return the detail path and original summary for field in the receipt."""
        status, headers, page = self.request(path + "/reviews")
        self.assertEqual((status, headers["Cache-Control"]), (200, "no-store"), page)
        item = next(row for row in page["items"] if row["source"]["field"] == field)
        return path + "/reviews/" + item["assertionId"], item

    def user(self, name, role):
        """Create and sign in a synthetic account with name and role."""
        status, _, user = self.request("/api/users", dict(username=name, displayName=name, password=PASSWORD, role=role))
        self.assertEqual(status, 201, user)
        return user["id"], session(api.DocumentsAPI.base, name)

    def problem(self, result, status, code):
        """Check the safe error status and machine code for an actual HTTP result."""
        actual, headers, problem = result
        self.assertEqual((actual, headers.get_content_type(), problem.get("code")),
                         (status, "application/problem+json", code), problem)

    def test_authenticated_scope_and_unsupported_sources(self):
        """Verify stable receipt-scoped identities, bounded reads, roles, CSRF and abstention."""
        path = self.published_ocr()
        other = self.published_ocr()
        details, item = self.target(path)
        self.assertNotEqual(item["assertionId"], self.target(other)[1]["assertionId"])
        self.problem(self.request(other + "/reviews/" + item["assertionId"]), 404, "review_assertion_not_found")
        other_target = other + "/reviews/" + item["assertionId"] + "/decisions"
        self.problem(self.request(other_target, decision("accept")), 404, "review_assertion_not_found")
        self.problem(call(api.DocumentsAPI.base, details), 401, "authentication_required")
        self.problem(call(api.DocumentsAPI.base, details + "/decisions", b"{}"), 401, "authentication_required")
        _, reader = self.user("review-reader", "reader")
        status, _, after = self.request(details, cookie=reader)
        self.assertEqual((status, after["version"], after["source"], after["history"]), (200, 0, item["source"], []))
        self.problem(self.request(details + "/decisions", decision("accept"), cookie=reader), 403, "forbidden")
        self.problem(self.request(details + "/decisions", decision("accept"), marked=False), 403, "workspace_request_required")
        self.problem(self.request(details + "/decisions", decision("accept", actorId=str(uuid.uuid4()))), 400,
                     "invalid_review_request")
        self.problem(self.request(details + "/decisions", decision("accept", expectedVersion="0")), 400, "invalid_review_request")
        self.problem(self.request(details + "/decisions", decision("correct", correctedValue="x" * 9000, reason="synthetic")),
                     413, "review_body_too_large")
        self.problem(self.request(path + "/reviews?limit=51"), 400, "invalid_review_request")
        localized = call(api.DocumentsAPI.base, path + "/reviews?limit=51",
                         headers={"Cookie": reader, "Accept-Language": "fr-CA"})
        self.problem(localized, 400, "invalid_review_request")
        self.assertEqual(localized[1]["Content-Language"], "fr")
        self.assertTrue(localized[2]["title"].startswith("Vérifiez"))
        self.problem(self.request(details + "?afterVersion=-1"), 400, "invalid_review_request")
        before, after = [self.request(path + f"/reviews?offset={i}&limit=1")[2] for i in (0, 1)]
        self.assertEqual(before["nextOffset"], 1)
        self.assertNotEqual(before["items"], after["items"])
        items = self.request(path + "/reviews")[2]["items"]
        duplicates = [row for row in items if row["source"]["field"] == "partId"]
        self.assertEqual(len(duplicates), 2)
        self.assertEqual(duplicates[0]["source"], duplicates[1]["source"])
        self.assertNotEqual(duplicates[0]["assertionId"], duplicates[1]["assertionId"])
        for field in ("declaredOrigin", "suggestedHs"):
            target = self.target(path, field)[0] + "/decisions"
            self.problem(self.request(target, decision("accept")), 409, "review_source_unresolved")
            payload = decision("correct", correctedValue="CA", reason="An invented reviewer note.")
            self.problem(self.request(target, payload), 409, "review_source_unresolved")
            self.assertEqual(self.request(target, decision("unresolved"))[0], 200)

    def test_native_correction_race_replay_and_restart(self):
        """Prove exact replay, version fencing, audit actor and durable unmodified workbook evidence."""
        _, media, data, _ = office("xlsx", ROWS)
        path = self.new_doc(data, media)
        key = path.rsplit("/", 1)[1]
        wait_state(key, "Completed", 1)
        details, item = self.target(path)
        technical = self.request(path + "/result")[2]
        self.assertEqual(technical["readerVersion"], "workbook/1")
        source = item["source"]
        self.assertEqual((source["rawValue"], source["normalizedValue"], source["unit"]), ("12.50", "12.50", "CAD"))
        self.assertIn({"locator": {"kind": "cells", "sheet": "Demo", "range": "B2"},
                       "excerpt": "12.50", "cellSource": "literal"}, source["evidence"])
        post = details + "/decisions"
        accepted = decision("accept", reason="Checked the printed amount at B2.")
        primary = self.request("/api/auth/me")[2]["id"]
        second_id, second = self.user("review-second", "admin")
        original = f"""SELECT xmin::text||':'||"ResultJson"::text FROM document_jobs WHERE "Id"='{key}';"""
        before, start = api.sql(original), api.sql("SELECT clock_timestamp()::text;")
        with ThreadPoolExecutor(max_workers=4) as pool:
            responses = list(pool.map(lambda _: self.request(post, accepted), range(4)))
        first = responses[0][2]
        self.assertTrue(all(response[0] == 200 and response[2] == first for response in responses), responses)
        self.assertEqual((first["version"], first["actorId"]), (1, primary))
        self.problem(self.request(post, accepted, cookie=second), 409, "review_operation_conflict")
        self.problem(self.request(post, dict(accepted, reason="changed")), 409, "review_operation_conflict")
        invalid = decision("correct", 1, correctedValue="12,30", correctedUnit="CAD", reason="synthetic")
        self.problem(self.request(post, invalid), 400, "invalid_review_request")
        trials = [decision("correct", 1, correctedValue=value, correctedUnit="cad", reason=f"Checked B2: {value}.")
                  for value in ("12.500", "13.25")]
        with ThreadPoolExecutor(max_workers=2) as pool:
            outcomes = list(pool.map(lambda payload: self.request(post, payload, cookie=second), trials))
        self.assertEqual(sorted(response[0] for response in outcomes), [200, 409])
        winner = next(i for i, response in enumerate(outcomes) if response[0] == 200)
        corrected = outcomes[winner][2]
        self.assertEqual((corrected["version"], corrected["actorId"], corrected["correctedValue"], corrected["correctedUnit"]),
                         (2, second_id, trials[winner]["correctedValue"], "CAD"))
        self.problem(outcomes[1 - winner], 409, "review_version_conflict")
        unresolved = decision("unresolved", 2, reason="New source statement needs clarification.")
        rejected = decision("reject", 3, reason="Do not rely on the disputed correction.")
        self.assertEqual(self.request(post, unresolved, cookie=second)[2]["version"], 3)
        self.assertEqual(self.request(post, rejected)[2]["version"], 4)
        end = api.sql("SELECT clock_timestamp()::text;")
        self.assertEqual(self.request(details + "?limit=1")[2]["nextAfterVersion"], 1)
        self.assertEqual(self.request(details + "?afterVersion=1&limit=1")[2]["history"], [corrected])
        self.assertEqual(self.request(details + "?afterVersion=4")[2]["history"], [])
        self.assertEqual(self.target(path)[1]["version"], 4)
        self.assertEqual(api.sql(original), before)
        api.compose("restart", "postgres", "api")
        api.DocumentsAPI.ready()
        audited = self.request(details)[2]
        self.assertEqual((audited["version"], audited["source"], audited["history"][0:2]), (4, source, [first, corrected]))
        verify_history(audited["history"], [(accepted, primary), (trials[winner], second_id),
                                            (unresolved, second_id), (rejected, primary)], start, end)
        self.assertEqual(audited["latestDecision"]["action"], "reject")
        self.assertEqual(self.request(post, accepted)[2], first)
        self.assertEqual(self.request(path + "/result")[2], technical)
        self.assertEqual(api.sql(original), before)

    def test_failed_event_rolls_back_first_snapshot(self):
        """Force a SQL error after a new snapshot can be inserted; prove there was no partial commit."""
        target, item = self.target(self.published_ocr())
        data = decision("accept")
        api.sql(f"""CREATE FUNCTION t6_reject_once() RETURNS trigger LANGUAGE plpgsql AS $fn$
          BEGIN IF NEW."OperationId"='{data['operationId']}' THEN
            RAISE EXCEPTION 'synthetic transaction fault';
          END IF; RETURN NEW; END; $fn$;
          CREATE TRIGGER t6_reject_once BEFORE INSERT ON candidate_review_decisions
          FOR EACH ROW EXECUTE FUNCTION t6_reject_once();""")
        try:
            failure = self.request(target + "/decisions", data)
            self.problem(failure, 503, "service_unavailable")
            self.assertNotIn("synthetic transaction fault", str(failure[2]))
            self.assertEqual(self.request(target)[2]["version"], 0)
            self.assertEqual(api.sql(f"""SELECT count(*) FROM candidate_review_sources
                WHERE "AssertionId"='{item['assertionId']}';"""), "0")
        finally:
            api.sql("DROP TRIGGER t6_reject_once ON candidate_review_decisions; DROP FUNCTION t6_reject_once();")
        recovered = self.request(target + "/decisions", data)
        self.assertEqual((recovered[0], recovered[2].get("version")), (200, 1), recovered)


if __name__ == "__main__":
    unittest.main(verbosity=2)
