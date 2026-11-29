"""Rehearse a populated, legacy-compatible expansion and the same V1 binary on modeled future scopes."""
import unittest
from uuid import UUID, uuid4

from observation_test_environment import terminal_run, wait_for
from origin_vault_baseline import admit
from origin_vault_coverage_probe import DECLARATION, IDENTITY, decisions, review_row
from origin_vault_directory_cases import (
    BOM, DECLARATION_BOOK, R1, applicability, exact_row, explicit_confirmed_link, originals,
    reader_account, request, stack,
)
from scoped_product_floor_fixture import (
    FLOOR_MIGRATION, FUTURE_REVISION, FUTURE_SHEET, configure, future_sources, model_line, model_link,
    retain_floor, select_api, simulate_switch, unchanged_legacy,
)


class ScopedProductReadFloor(unittest.TestCase):
    """Only the obsolete and compatibility binaries run; modeled scope rows do not implement a future writer."""

    def coverage(self, receipt, revision, total, value, country):
        """Demand the exact scoped material and documented shares from the real tracker."""
        view = request(self.reader,
                       f"/api/product-lines/tracker?productKey={R1}&revision={revision}&bomReceiptId={receipt}")
        self.assertEqual((view["totalValue"], view["evidenceCoveragePercent"]), (total, value))
        self.assertEqual(view["lines"][0]["originCountry"], country)
        return view["lines"][0]

    def test_compatibility_floor_over_old_and_modeled_scoped_data(self):
        """Verify additivity, V0 before switching, and V1 reads/write refusals on both schema shapes."""
        old = configure(self.addCleanup)
        self.reader = reader_account(stack.DocumentsAPI.cookie)[1]
        admin = stack.DocumentsAPI.cookie
        fixtures = [item for item in originals().items() if item[0] in (BOM, DECLARATION_BOOK)]
        fixtures.extend((name, (media, body)) for name, media, body in future_sources())
        docs = {name: str(UUID(admit(name, media, data, self.reader))) for name, (media, data) in fixtures}
        wait_for(lambda: all(terminal_run(receipt) for receipt in docs.values()))
        original, future = docs[BOM], docs["independent-revision.xlsx"]
        cert = docs["independent-certificate.xlsx"]

        line, _, _ = explicit_confirmed_link(admin, self.reader, docs, lambda: self.coverage(original, "R1", 1000, 0, None))
        ref = decisions(request, admin, future, review_row(request, self.reader, future, R1, 4), IDENTITY)
        claimed = decisions(request, admin, cert, review_row(request, self.reader, cert, FUTURE_SHEET, 2), DECLARATION)
        refused = {"operationId": str(uuid4()), "reason": "Independent revision before expanded scope", "source": ref}
        self.assertEqual(request(admin, "/api/product-lines", refused, status=409)["code"], "product_line_exists")
        original_detail = request(self.reader, f"/api/product-lines/{line}")
        self.rely_before_expand(admin, line, original_detail)
        old_digest = unchanged_legacy(line)
        self.coverage(original, "R1", 1000, 68.98, "MX")
        self.coverage(future, FUTURE_REVISION, 120, 0, None)

        v1 = select_api()
        self.assertEqual(stack.sql(f"""
            SELECT count(*) FROM "__EFMigrationsHistory" WHERE "MigrationId" = '{FLOOR_MIGRATION}';
            """), "1")
        self.assertEqual(stack.sql("SELECT count(*) FROM private_product_scopes;"), "0")
        self.assertEqual(unchanged_legacy(line), old_digest)
        self.coverage(original, "R1", 1000, 68.98, "MX")

        self.assertEqual(select_api(old), old)
        self.coverage(original, "R1", 1000, 68.98, "MX")
        self.assertEqual(unchanged_legacy(line), old_digest)
        # Authorized old writes must remain available on the expanded schema before any scoped records exist.
        unrelated = {"operationId": str(uuid4()), "reason": "Unrelated synthetic legacy replay",
                     "identity": {"productId": "LEGACY-X", "lineId": "L-M", "partId": "PN-M"}}
        inserted = request(stack.DocumentsAPI.cookie, "/api/product-lines", unrelated)
        self.assertEqual(request(stack.DocumentsAPI.cookie, "/api/product-lines", unrelated)["id"], inserted["id"])

        self.assertEqual(select_api(v1), v1)
        simulate_switch()
        scoped, scope = model_line(self.reader, original_detail["line"], ref, FUTURE_REVISION, "L-N")
        template = original_detail["links"][0]
        link = model_link(scoped, template, claimed)
        self.coverage(original, "R1", 1000, 68.98, "MX")
        self.assertEqual(self.coverage(future, FUTURE_REVISION, 120, 100, "CN")["proofLineId"], scoped)
        wrong = request(self.reader, f"/api/product-lines/tracker?productKey={R1}&revision=R1&bomReceiptId={future}")
        self.assertEqual((wrong["lines"], wrong["evidenceCoveragePercent"]), ([], None))
        self.verify_scoped_reads_and_guards(scoped, link, future, cert, refused)

        # Model an invalid coexistence pair on the identical original physical row; no first-match shortcut may count it.
        shadow, _ = model_line(self.reader, original_detail["line"], original_detail["line"]["source"], "R1", "L-A")
        ambiguous = self.coverage(original, "R1", 1000, 0, None)
        self.assertEqual((ambiguous["originIssue"], ambiguous["proofLineId"]), ("bom_scope_unconfirmed", None))
        self.assertTrue(request(self.reader, f"/api/product-lines/{shadow}")["baselineActive"])
        self.coverage(future, FUTURE_REVISION, 120, 100, "CN")
        # A recorded bad pin in this isolated fixture should remain visible only as history, never qualify a different source.
        stack.sql(f"UPDATE private_product_scopes SET source_fingerprint = repeat('0', 64) WHERE id = '{scope}';")
        self.assertFalse(request(self.reader, f"/api/product-lines/{scoped}")["baselineActive"])
        self.coverage(future, FUTURE_REVISION, 120, 0, None)
        self.assertEqual(unchanged_legacy(line), old_digest)
        retain_floor(v1)

    def rely_before_expand(self, admin, line, detail):
        """Preserve an actual pre-expansion reliance event, not a fabricated product JSON placeholder."""
        comparison = next(item for item in detail["comparisons"] if item["field"] == "declaredOrigin")
        source, = comparison["sources"]
        reliance = request(admin, f"/api/product-lines/{line}/reliance",
                           {"operationId": str(uuid4()), "reason": "Invented explicit reliance",
                            "field": "declaredOrigin", "action": "rely_on_source", "assertionId": source["assertionId"],
                            "expectedVersion": 0, "revision": comparison["revision"]})
        self.assertEqual(reliance["version"], 1)

    def verify_scoped_reads_and_guards(self, scoped, link, future, cert, refused):
        """Allow narrow historical reads, guard unqualified legacy writes and preserve exact reverse origin use."""
        route = f"/api/product-lines/{scoped}"
        self.assertTrue(request(self.reader, route)["baselineActive"])
        request(None, route, status=401)
        page = request(self.reader, "/api/product-lines")
        self.assertNotIn(scoped, [line["id"] for line in page])
        self.assertEqual(request(self.reader, route + "/history?field=declaredOrigin"), [])
        for suffix in ("links", "reliance"):
            current = request(self.reader, route)
            comp = next(item for item in current["comparisons"] if item["field"] == "declaredOrigin")
            body = {"operationId": str(uuid4()), "reason": "This unscoped write must be refused"}
            body |= {"source": current["links"][0]["source"]} if suffix == "links" else {
                "field": "declaredOrigin", "expectedVersion": 0, "action": "unresolved", "revision": comp["revision"],
            }
            request(self.reader, f"{route}/{suffix}", body, status=403)
            self.assertEqual(request(stack.DocumentsAPI.cookie, f"{route}/{suffix}", body, status=404)["code"],
                             "product_line_not_found")
        self.assertEqual(request(stack.DocumentsAPI.cookie, "/api/product-lines", refused, status=409)["code"],
                         "product_line_exists")
        target = exact_row(self.reader, future, R1, 4)
        origin = exact_row(self.reader, cert, FUTURE_SHEET, 2)
        for receipt, source, counterpart in ((future, target, origin), (cert, origin, target)):
            use, = request(self.reader, applicability(receipt, source["rowKey"]))["recordedUses"]
            self.assertEqual((use["linkId"], use["state"], use["target"]["rowKey"]), (link, "usable", counterpart["rowKey"]))


if __name__ == "__main__":
    unittest.main(verbosity=2)
