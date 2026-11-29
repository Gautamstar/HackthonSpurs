"""Verify private work continuation with real isolated PostgreSQL, API and native workbook Worker."""
from concurrent.futures import ThreadPoolExecutor
from secrets import token_urlsafe
import unittest
from uuid import uuid4

from observation_test_environment import stack, technical_digest
from origin_vault_baseline import request
from origin_vault_coverage_probe import review_row
from origin_vault_fixtures import PRODUCT, ambiguous_book, clean_bom
from test_applicability import observed_row, received
from work_continuation_environment import MIGRATION, prepare, switch
from work_continuation_wire import live_case, validate_wire
from workspace_client import api_json, session

ROUTE = "/api/workspace/continuation"


class WorkContinuation(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start only the real local services with invented data and isolated storage."""
        cls.wire = []
        prepare(cls.addClassCleanup)
        cls.bom = received("continuation-bom.xlsx", clean_bom())
        cls.partial = received("continuation-partial.xlsx", ambiguous_book())
        assert stack.sql("SELECT to_regclass('workspace_work_continuations') IS NULL;") == "t"
        prior = tuple(technical_digest(receipt) for receipt in (cls.bom, cls.partial))
        switch("current", build=True)
        cls.bootstrap = stack.DocumentsAPI.cookie
        assert prior == tuple(technical_digest(receipt) for receipt in (cls.bom, cls.partial))
        assert stack.sql(f"""SELECT count(*) FROM "__EFMigrationsHistory"
                            WHERE "MigrationId" = '{MIGRATION}';""") == "1"
        cls.material = cls.destination(cls.bom, PRODUCT, 4)
        cls.neighbor = cls.destination(cls.bom, PRODUCT, 5)
        cls.exception = cls.destination(cls.partial, "Nomenclature", 4) | {
            "kind": "exception", "issueCode": "missing_fields",
        }

    @classmethod
    def tearDownClass(cls):
        """Check actual route response shapes together without starting another environment."""
        validate_wire(cls.wire)

    @staticmethod
    def destination(document, sheet, row):
        """Create a typed continuation address from an independently known physical source coordinate."""
        return dict(kind="row", documentId=document, projectionVersion=1, rowKey=observed_row(document, sheet, row))

    def account(self, role="admin"):
        """Provision an isolated synthetic account and sign in without retained browser storage."""
        username, password = "resume-" + uuid4().hex[:12], token_urlsafe(32)
        user = request(self.bootstrap, "/api/users",
                       dict(username=username, password=password, displayName="Invented work operator", role=role), status=201)
        return user["id"], username, password, session(stack.DocumentsAPI.base, username, password)

    @staticmethod
    def save(expected, target):
        """Create an explicit save/clear envelope with its own private operation identity."""
        return dict(operationId=str(uuid4()), expectedVersion=expected, target=target)

    def check_head(self, cookie, expected):
        """Read one private response and ensure the no-store policy and exact safe shape."""
        response = api_json(stack.DocumentsAPI.base, ROUTE, cookie=cookie, marked=False)
        self.wire.append(live_case("get", expected["state"], response))
        self.assertEqual((response[0], response[2]), (200, expected))

    def test_live_save_clear_and_problems_match_openapi(self):
        """Capture explicit-null input, omitted response members and typed HTTP problems in the same stack."""
        _, _, _, owner = self.account()
        target = self.material | dict(issueCode=None, assertionId=None, assertionVersion=None)
        initial = self.save(0, target)
        for label, body, marked, expected in (
            ("save", initial, True, (200, {"version": 1})),
            ("old head", self.save(0, None), True, (409, "work_continuation_version_conflict")),
            ("omitted target", dict(operationId=str(uuid4()), expectedVersion=1), True,
             (400, "invalid_work_continuation_request")),
            ("missing marker", self.save(1, None), False, (403, "workspace_request_required")),
            ("oversize", initial | {"padding": "x" * 4096}, True, (413, "work_continuation_body_too_large")),
        ):
            response = api_json(stack.DocumentsAPI.base, ROUTE, body, owner, marked=marked)
            self.wire.append(live_case("post", label, response))
            self.assertEqual((response[0], response[2] if response[0] == 200 else response[2]["code"]), expected)
        self.check_head(owner, dict(version=1, state="ready", target=self.material))
        cleared = api_json(stack.DocumentsAPI.base, ROUTE, self.save(1, None), owner)
        self.wire.append(live_case("post", "clear", cleared))
        self.assertEqual((cleared[0], cleared[2]), (200, {"version": 2}))
        self.check_head(owner, dict(version=2, state="empty", target=None))

    def test_previous_binaries_preserve_state_after_additive_upgrade(self):
        """Roll back API binaries only and restore the candidate without dropping navigation or document data."""
        user, username, password, owner = self.account()
        request(owner, ROUTE, self.save(0, self.material))
        original = technical_digest(self.bom)
        switch("prior")
        try:
            self.assertEqual(api_json(stack.DocumentsAPI.base, ROUTE, cookie=owner)[0], 404)
            self.assertEqual(technical_digest(self.bom), original)
            self.assertEqual(stack.sql(
                f"SELECT count(*) FROM workspace_work_continuations WHERE account_id='{user}';"), "1")
        finally:
            switch("current")
            type(self).bootstrap = stack.DocumentsAPI.cookie
        fresh = session(stack.DocumentsAPI.base, username, password)
        self.check_head(fresh, dict(version=1, state="ready", target=self.material))
        self.assertEqual(technical_digest(self.bom), original)
    def test_signout_fresh_login_and_account_boundaries(self):
        """Never read another account's pointer, including a former admin's pointer after demotion."""
        user, username, password, owner = self.account()
        _, _, _, other = self.account()
        _, _, _, reader = self.account("reader")
        self.check_head(owner, dict(version=0, state="empty", target=None))
        anonymous = api_json(stack.DocumentsAPI.base, ROUTE, marked=False)
        self.wire.append(live_case("get", "anonymous", anonymous))
        self.assertEqual(anonymous[0], 401)
        saved = self.save(0, self.exception)
        self.assertEqual(request(owner, ROUTE, saved), {"version": 1})
        self.check_head(other, dict(version=0, state="empty", target=None))
        self.check_head(reader, dict(version=0, state="read_only", target=None))
        denied = api_json(stack.DocumentsAPI.base, ROUTE, saved, reader)
        self.wire.append(live_case("post", "reader denied", denied))
        self.assertEqual((denied[0], denied[2]["code"]), (403, "forbidden"))
        self.assertEqual(api_json(stack.DocumentsAPI.base, "/api/auth/logout", cookie=owner, method="POST")[0], 204)
        request(owner, ROUTE, status=401)
        fresh = session(stack.DocumentsAPI.base, username, password)
        self.check_head(fresh, dict(version=1, state="ready", target=self.exception))

        status, _, _ = api_json(stack.DocumentsAPI.base, f"/api/users/{user}", {"role": "reader"},
                                self.bootstrap, method="PATCH")
        self.assertEqual(status, 200)
        request(fresh, ROUTE, status=401)
        demoted = session(stack.DocumentsAPI.base, username, password)
        self.check_head(demoted, dict(version=0, state="read_only", target=None))

    def test_optimistic_concurrent_save_and_persistent_replay(self):
        """Duplicate receipt, wrong shape reuse, concurrent writes, old operation replay and clear are distinct."""
        user, _, _, owner = self.account()
        body = self.save(0, self.material)
        wrong = body | {"target": self.neighbor}
        for attempt in (body, body):
            self.assertEqual(request(owner, ROUTE, attempt), {"version": 1})
        self.assertEqual(request(owner, ROUTE, wrong, status=409)["code"], "work_continuation_operation_conflict")
        options = [(self.save(1, target), target) for target in (self.neighbor, self.exception)]
        with ThreadPoolExecutor(max_workers=2) as pool:
            def submit(option):
                """Race a valid change in this fresh account on the same observed version."""
                return api_json(stack.DocumentsAPI.base, ROUTE, option[0], owner)[::2]
            settled = list(pool.map(submit, options))
        self.assertEqual(sorted(status for status, _ in settled), [200, 409])
        winner = next(i for i, (status, _) in enumerate(settled) if status == 200)
        loser = 1 - winner
        self.assertEqual(settled[loser][1]["code"], "work_continuation_version_conflict")
        self.assertEqual(request(owner, ROUTE, body), {"version": 1})
        self.check_head(owner, dict(version=2, state="ready", target=options[winner][1]))
        cleared = self.save(2, None)
        self.assertEqual(request(owner, ROUTE, cleared), {"version": 3})
        self.assertEqual(request(owner, ROUTE, body), {"version": 1})
        self.check_head(owner, dict(version=3, state="empty", target=None))
        self.assertEqual(stack.sql(f"""
            SELECT count(*) FROM workspace_work_continuation_ops WHERE account_id='{user}';
            """), "3")
        self.assertEqual(stack.sql(f"""
            SELECT target IS NULL AND source_fingerprint IS NULL FROM workspace_work_continuations WHERE account_id='{user}';
            """), "t")

    def test_row_issue_assertion_freshness_and_strict_envelope(self):
        """An unbound review, arbitrary URL, omitted clear selector, unknown issue or newer decision cannot redirect work."""
        _, _, _, owner = self.account()
        missing = self.material | {"kind": "exception", "issueCode": "missing_fields"}
        for target in (missing, self.material | {"projectionVersion": 2}):
            problem = request(owner, ROUTE, self.save(0, target), status=409)
            self.assertEqual(problem["code"], "work_continuation_target_unavailable")
        for bad in (self.save(0, self.material | {"url": "https://example.invalid"}),
                    self.save(0, self.material | {"rowKey": "x" * 257}),
                    {"operationId": str(uuid4()), "expectedVersion": 0}):
            self.assertEqual(request(owner, ROUTE, bad, status=400)["code"], "invalid_work_continuation_request")
        bad = self.save(0, self.material) | {"accountId": self.bom}
        self.assertEqual(request(owner, ROUTE, bad, status=400)["code"], "invalid_work_continuation_request")
        refused, _, error = api_json(stack.DocumentsAPI.base, ROUTE, self.save(0, self.material), owner, marked=False)
        self.assertEqual((refused, error["code"]), (403, "workspace_request_required"))

        claim = review_row(request, owner, self.bom, PRODUCT, 4)["partId"]
        pending = self.material | {"kind": "review", "assertionId": claim["assertionId"], "assertionVersion": 0}
        sibling = pending | {"rowKey": self.neighbor["rowKey"]}
        self.assertEqual(request(owner, ROUTE, self.save(0, sibling), status=409)["code"],
                         "work_continuation_target_unavailable")
        request(owner, ROUTE, self.save(0, pending))
        self.check_head(owner, dict(version=1, state="ready", target=pending))
        request(owner, f"/api/documents/{self.bom}/reviews/{claim['assertionId']}/decisions",
                dict(operationId=str(uuid4()), expectedVersion=0, action="accept", reason="Synthetic verified field"))
        self.check_head(owner, dict(version=1, state="unavailable", target=None))
        self.assertEqual(request(owner, ROUTE, self.save(1, None)), {"version": 2})
        self.assertEqual(stack.sql("SELECT count(*) FROM private_product_links;"), "0")
        self.assertEqual(stack.sql("SELECT count(*) FROM private_product_reliance;"), "0")


if __name__ == "__main__":
    unittest.main(verbosity=2)
