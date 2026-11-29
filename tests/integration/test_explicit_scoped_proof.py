"""Verify enabled V2 actions, actual synthetic switch and populated rollback to the retained exact V1 binary."""
from contextlib import ExitStack
import tempfile
import unittest
from uuid import uuid4

from explicit_scoped_proof_cases import (
    approved, case_path, check_coverage, check_uses, draft, import_inputs, other_admin, read_original,
)
from explicit_scoped_proof_stack import CLONE_DB, ORIGINAL_DB, activate, clone_exact, digest, retained_floor, sql, start, switch
from explicit_scoped_proof_wire import CaseWire
from origin_vault_coverage_probe import DECLARATION, IDENTITY
from origin_vault_directory_cases import R1, explicit_confirmed_link, request, stack
from scoped_product_floor_fixture import FUTURE_SHEET, unchanged_legacy


class ExplicitScopedProof(unittest.TestCase):
    """Prove distinct intentions, isolated exact scope, historical pinning, and post-switch binary rollback."""

    def test_explicit_actions_and_exact_floor_on_populated_clone(self):
        """Run actual V2 create/adopt/link/renew/rely, compare authority on exact V1, and return to the same V2 image."""
        self.wire = CaseWire()
        with ExitStack() as done:
            local = stack.ROOT / ".local"
            local.mkdir(exist_ok=True)
            directory = done.enter_context(tempfile.TemporaryDirectory(prefix="explicit-scope-", dir=local))
            v2 = start(done.callback, directory)
            v1 = retained_floor()
            self.admin = stack.DocumentsAPI.cookie
            self.reader, docs, self.operands = import_inputs(self.admin)
            old, old_source, future, cert = self.operands

            pending = self.wire.capture(self.reader, case_path(future), "read disabled")
            self.assertFalse(pending["writesEnabled"])
            self.assertEqual((pending["baseline"]["kind"], pending["target"]["revision"]), ("missing", "R8"))
            self.assertTrue(any(item["field"] == "partId" and item["version"] == 0 and item["assertion"]["evidence"]
                                for item in pending["target"]["assertions"]))
            self.wire.capture(None, case_path(future), "anonymous", status=401)
            self.wire.capture(self.reader, case_path((future[0], future[1] + 1, future[2])), "stale generation", status=409)
            self.exercise_selectors(future, cert)
            old_line, historical_root, _ = explicit_confirmed_link(self.admin, self.reader, docs, lambda: None)
            material = approved(self.admin, self.reader, future, R1, 4, IDENTITY)
            certificate = approved(self.admin, self.reader, cert, FUTURE_SHEET, 2, DECLARATION)
            old_digest = unchanged_legacy(old_line)

            path, _, establish = draft(self.reader, future, "establish", cert, assertions=material)
            self.assertEqual(self.wire.capture(self.reader, path, "reader denied", establish, 403)["code"], "forbidden")
            self.reject(path, establish, "proof_case_disabled")
            self.admin = activate(v2, True)
            self.reject(path, establish, "proof_case_disabled")
            self.assertEqual(sql("SELECT count(*) FROM private_product_scopes;"), "0")
            switch()
            self.assertEqual(unchanged_legacy(old_line), old_digest)
            check_coverage(self.reader, old, future, 68.98, 0)
            new_line = self.wire.capture(self.admin, path, "establish", establish)["lineId"]
            self.assertEqual(self.wire.capture(self.admin, path, "establish replay", establish)["lineId"], new_line)
            self.assertEqual(unchanged_legacy(old_line), old_digest)

            check_uses(self.reader, future, cert, {})
            old_view = self.wire.capture(self.reader, case_path(old), "legacy case")
            self.assertEqual(old_view["baseline"], {"kind": "legacy", "lineId": old_line})
            old_pins = [{"assertionId": item["assertionId"], "version": item["version"]}
                        for item in old_view["target"]["assertions"] if item["field"] in IDENTITY]
            adopt_path, _, adopt = draft(self.reader, old, "establish", assertions=old_pins, legacyLineId=old_line)
            self.reject(adopt_path, adopt | {"legacyLineId": str(uuid4())}, "proof_case_unavailable")
            self.assertEqual(self.wire.capture(self.admin, adopt_path, "adopt legacy", adopt)["lineId"], old_line)
            self.assertEqual(unchanged_legacy(old_line), old_digest)
            check_uses(self.reader, old, old_source, {historical_root: "usable"})
            check_coverage(self.reader, old, future, 68.98, 0)

            root, first, child = self.exercise_source(future, cert, old_source, certificate, new_line)
            self.exercise_reliance(future, cert, child)
            check_coverage(self.reader, old, future, 68.98, 100)
            check_uses(self.reader, future, cert, {root: "historical", first: "historical", child: "usable"})
            before_copy = digest(ORIGINAL_DB)
            original = read_original(cert)
            clone_exact()
            self.assertEqual(digest(CLONE_DB), before_copy)

            rollback_admin = activate(v1, False, clone=True)
            request(self.reader, case_path(future, cert), status=404)
            check_coverage(self.reader, old, future, 68.98, 100)
            check_uses(self.reader, old, old_source, {historical_root: "usable"})
            check_uses(self.reader, future, cert, {root: "historical", first: "historical", child: "usable"})
            self.assertEqual(read_original(cert), original)
            self.assertEqual(digest(CLONE_DB), before_copy)
            legacy_attempt = dict(operationId=str(uuid4()), reason="Legacy call cannot alter scoped history",
                                  source={"documentId": cert[0], "assertions": certificate})
            request(rollback_admin, f"/api/product-lines/{new_line}/links", legacy_attempt, status=404)

            self.admin = activate(v2, True, clone=True)
            self.assertEqual(digest(CLONE_DB), before_copy)
            check_uses(self.reader, future, cert, {root: "historical", first: "historical", child: "usable"})
            proof = self.wire.capture(self.reader, case_path(future, cert), "V2 restored proof and genealogy")
            self.assertEqual([entry["action"] for entry in proof["events"]], ["rely", "renew", "renew", "link", "establish"])
            self.assertEqual(proof["proof"]["comparisons"][-1]["history"][-1]["selectedLinkId"], child)
            self.exercise_reliance(future, cert, child, "unresolved")
            check_coverage(self.reader, old, future, 68.98, 0)
            self.assertEqual(digest(ORIGINAL_DB), before_copy, "Returning to V2 touched the original fixture instead of the restored copy.")
            self.wire.validate()

    def exercise_selectors(self, target, source):
        """Verify the runtime rejects partial, repeated or unknown query members and a missing request marker."""
        route = case_path(target)
        for suffix in ("&sourceDocumentId=" + source[0], "&projectionVersion=1", "&lineId=" + target[0]):
            invalid = self.wire.capture(self.reader, route + suffix, "malformed selectors", status=400)
            self.assertEqual(invalid["code"], "invalid_proof_case")
        absent = case_path((target[0], target[1], "invented-unknown-row"))
        missing_row = self.wire.capture(self.reader, absent, "missing exact row", status=404)
        self.assertEqual(missing_row["code"], "observation_row_not_found")
        missing = self.wire.capture(self.admin, route, "missing request marker", {}, 403, marked=False)
        self.assertEqual(missing["code"], "workspace_request_required")
        malformed = self.wire.capture(self.admin, route, "unknown caller actor", {"actorId": source[0]}, 400)
        self.assertEqual(malformed["code"], "invalid_product_request")
        large = self.wire.capture(self.admin, route, "oversize request", {"reason": "x" * 16384}, 413)
        self.assertEqual(large["code"], "product_body_too_large")

    def exercise_source(self, future, cert, wrong, pins, line_id):
        """Reject cross-revision, duplicate and cross-actor replay; only explicit fresh pins restore coverage."""
        old = self.operands[0]
        bad_path, _, bad = draft(self.reader, future, "link", wrong, assertions=pins)
        self.reject(bad_path, bad, "proof_case_unavailable")
        path, shown, link = draft(self.reader, future, "link", cert, assertions=pins)
        self.assertIn("link", shown["availableActions"])
        missing_source = self.wire.capture(self.admin, case_path(future), "link without source", link, 400)
        self.assertEqual(missing_source["code"], "invalid_proof_case")
        duplicates = pins + [pins[0] | {"version": pins[0]["version"] + 1}]
        duplicated_pin = self.wire.capture(self.admin, path, "same assertion at two versions", link | {"assertions": duplicates}, 400)
        self.assertEqual(duplicated_pin["code"], "invalid_proof_case")
        root = self.wire.capture(self.admin, path, "link", link)["eventId"]
        self.assertEqual(request(self.admin, path, link)["eventId"], root)
        self.assertEqual(request(other_admin(self.admin), path, link, status=409)["code"], "product_operation_conflict")
        self.reject(path, link | {"reason": "Changed operation meaning"}, "product_operation_conflict")
        self.reject(path, link | {"operationId": str(uuid4())}, "proof_case_changed")
        check_coverage(self.reader, old, future, 68.98, 100)
        check_uses(self.reader, future, cert, {root: "usable"})

        claims = {item["field"]: item for item in shown["source"]["assertions"]}
        origin = claims["declaredOrigin"]["assertionId"]
        review = f"/api/documents/{cert[0]}/reviews/{origin}/decisions"
        for expected, action in ((1, "reject"), (2, "accept")):
            body = dict(operationId=str(uuid4()), action=action, reason=f"Synthetic scoped {action}", expectedVersion=expected)
            self.assertEqual(request(self.admin, review, body)["version"], expected + 1)
            check_coverage(self.reader, old, future, 68.98, 0)
            check_uses(self.reader, future, cert, {root: "historical"})

        refreshed = [item | ({"version": 3} if item["assertionId"] == origin else {}) for item in pins]
        path, case, renew = draft(self.reader, future, "renew", cert, linkId=root, assertions=refreshed)
        self.assertIn("renew", case["availableActions"])
        self.assertEqual(case["renewableLinkId"], root)
        self.reject(path, renew | {"assertions": pins}, "product_source_unconfirmed")
        self.wire.capture(self.reader, path, "explicit renewal available")
        child = self.wire.capture(self.admin, path, "renew", renew)
        self.assertEqual(child["lineId"], line_id)
        self.assertEqual(request(self.admin, path, renew), child)
        self.reject(path, renew | {"operationId": link["operationId"]}, "product_operation_conflict")
        first = child["eventId"]
        for expected, action in ((3, "reject"), (4, "accept")):
            body = dict(operationId=str(uuid4()), action=action, reason=f"Synthetic scoped {action}", expectedVersion=expected)
            self.assertEqual(request(self.admin, review, body)["version"], expected + 1)
            check_coverage(self.reader, old, future, 68.98, 0)
            check_uses(self.reader, future, cert, {root: "historical", first: "historical"})
        latest = [item | ({"version": 5} if item["assertionId"] == origin else {}) for item in pins]
        path, case, second = draft(self.reader, future, "renew", cert, linkId=first, assertions=latest)
        self.assertEqual(case["renewableLinkId"], first)
        self.reject(path, second | {"linkId": root}, "proof_case_unavailable")
        event = self.wire.capture(self.admin, path, "renew successor", second)
        self.assertEqual(request(self.admin, path, renew), child, "Renewal replay must not resolve to a later authorization.")
        return root, first, event["eventId"]

    def exercise_reliance(self, future, cert, link, action="rely_on_source"):
        """Pin the exact current link and comparison, and distinguish relying from leaving unresolved."""
        path = case_path(future, cert)
        case = request(self.reader, path)
        comp = next(item for item in case["proof"]["comparisons"] if item["field"] == "declaredOrigin")
        pins = ({"linkId": link, "assertionId": next(item for item in comp["sources"] if item["linkId"] == link)["assertionId"]}
                if action == "rely_on_source" else {})
        body = dict(operationId=str(uuid4()), reason="Separate reviewed reliance in a synthetic exact scope",
                    action="rely", expectedDigest=case["expectedDigest"], caseId=case["caseId"],
                    decision=action, field=comp["field"], revision=comp["revision"],
                    expectedVersion=len(comp["history"]), **pins)
        self.reject(path, body | {"expectedVersion": len(comp["history"]) + 2}, "product_version_conflict")
        result = self.wire.capture(self.admin, path, "rely " + action, body)
        self.assertEqual(request(self.admin, path, body), result)

    def reject(self, path, body, error):
        """Require a private conflict without any false successful action receipt."""
        self.assertEqual(self.wire.capture(self.admin, path, error, body, 409)["code"], error)


if __name__ == "__main__":
    unittest.main(verbosity=2)
