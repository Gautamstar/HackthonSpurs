"""Private value tracker via real local HTTP, PostgreSQL, and native workbook worker."""
import time
import unittest
import uuid
from urllib.parse import urlencode

from product_proof_fixture import login, workspace
from value_tracker_fixture import PRODUCT, bom, costing, declaration, upload
from workspace_client import api_json


TRACKER = "/api/product-lines/tracker"


class ValueTracker(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Create only a new loopback demo project with temporary database and original volumes."""
        cls.base, _ = workspace(cls.addClassCleanup)

    def setUp(self):
        """Authenticate the two fixture accounts against the real workspace."""
        self.admin = login(self.base)
        self.reader = login(self.base, reader=True)

    def request(self, path, *, identity="admin", data=None, wanted=200):
        """Call one private route with the selected session, using no request marker on GETs."""
        cookie = {"admin": self.admin, "reader": self.reader, "anonymous": None}[identity]
        status, headers, body = api_json(self.base, path, data=data, cookie=cookie, marked=data is not None)
        self.assertEqual(status, wanted, (path, body))
        self.assertEqual(headers.get("Cache-Control"), "no-store")
        return body

    def published(self, name, book):
        """Upload a synthetic workbook and wait for the real native worker to persist it."""
        receipt = upload(self.base, self.admin, name, book)
        for _ in range(100):
            view = self.request(f"/api/documents/{receipt}")
            self.assertNotEqual(view["state"], "Failed", view)
            if view["state"] == "Completed":
                return receipt
            time.sleep(.25)
        self.fail(f"Synthetic workbook did not finish: {name}")

    def row(self, receipt, physical):
        """Read cited review candidates for the requested physical native row."""
        result = self.request(f"/api/documents/{receipt}/reviews?limit=50")
        return {item["source"]["field"]: item for item in result["items"]
                if item.get("workbookRow", {}).get("row") == physical}

    def decide(self, receipt, item, *, version=0, action="accept"):
        """Append an operation to one exact assertion and expected current version."""
        return self.request(f'/api/documents/{receipt}/reviews/{item["assertionId"]}/decisions',
                            data=dict(operationId=str(uuid.uuid4()), expectedVersion=version, action=action,
                                      reason="Verified synthetic source cells"))

    def source(self, receipt, row, fields):
        """Approve each explicitly named assertion and return its pinned source reference."""
        assertions = []
        for field in fields:
            item = row[field]
            self.decide(receipt, item)
            assertions.append(dict(assertionId=item["assertionId"], version=1))
        return dict(documentId=receipt, assertions=assertions)

    def approved_link(self, bom_receipt, bom_row, declaration_receipt, source_row):
        """Create a reviewed native baseline and associate the matching all-native declaration row."""
        identity = ("productId", "lineId", "partId")
        baseline = self.row(bom_receipt, bom_row)
        title = baseline["productId"]["source"]
        self.assertEqual((title["normalizedValue"], title["evidence"][0]["locator"]["range"]), (PRODUCT, "A1"))
        self.assertIn("Engineering BOM", title["evidence"][0]["excerpt"])
        line = self.request("/api/product-lines", data=dict(operationId=str(uuid.uuid4()),
                            reason="Reviewed synthetic engineering line",
                            source=self.source(bom_receipt, baseline, identity)))
        self.assertEqual((line["basis"], line["location"]["row"]), ("workbook", bom_row))
        declaration_fields = (*identity, "declaredOrigin", "documentType", "validTo")
        reviewed = self.source(declaration_receipt, source_row, declaration_fields)
        # No document approval is a product link. Check the target before posting one.
        before_link = self.request(self.tracker_path(bom_receipt, "B"), identity="reader")
        unlinked, = [row for row in before_link["lines"] if row["partId"] == line["identity"]["partId"]]
        self.assertEqual((unlinked["originStatus"], unlinked["originProofs"]), ("unknown", []))
        detail = self.request(f'/api/product-lines/{line["id"]}/links', data=dict(operationId=str(uuid.uuid4()),
                              reason="Matched exact synthetic declaration and input identifiers", source=reviewed))
        origin, = [item for item in detail["comparisons"] if item["field"] == "declaredOrigin"]
        self.assertTrue(origin["sources"][0]["eligibleForReliance"])
        return line["id"]

    def inventory(self):
        """Exercise cursor paging to discover all receipts without relying on file names or copied identifiers."""
        path = "/api/documents?limit=1"
        receipts = set()
        for _ in range(10):
            page = self.request(path, identity="reader")
            receipts.update(item["id"] for item in page["items"])
            if page["nextCursor"] is None:
                return receipts
            path = "/api/documents?" + urlencode(dict(limit=1, cursor=page["nextCursor"]))
        self.fail("Unexpected receipt inventory cursor cycle")

    def tracker_path(self, receipt, revision, cost=None):
        """Encode explicit scope and optionally a separately selected costing receipt."""
        query = dict(productKey=PRODUCT, revision=revision, bomReceiptId=receipt)
        if cost:
            query["costingReceiptId"] = cost
        return TRACKER + "?" + urlencode(query)

    def test_native_selection_evidence_coverage_and_withdrawal(self):
        """Check real scope selection, input citations, mixed documented origin, and withdrawal."""
        complete = self.published("invented-release-b.xlsx", bom("B"))
        partial = self.published("invented-release-c.xlsx", bom("C", missing=True))
        proof = self.published("invented-declaration.xlsx", declaration())
        cost = self.published("invented-standard-costing.xlsx", costing())
        self.assertEqual(self.inventory(), {complete, partial, proof, cost})
        scope_path = TRACKER + "/scopes?" + urlencode(dict(bomReceiptId=complete))
        path = self.tracker_path(complete, "B")
        for route in (scope_path, path):
            self.request(route, identity="anonymous", wanted=401)
        self.request(scope_path + "&bomReceiptId=" + partial, identity="reader", wanted=400)
        self.request(self.tracker_path(complete, "B", str(uuid.uuid4())), identity="reader", wanted=404)
        scope, = self.request(scope_path, identity="reader")["scopes"]
        self.assertEqual((scope["productKey"], scope["revision"], scope["source"]),
                         (PRODUCT, "B", dict(documentId=complete, sheet=PRODUCT, cells=["A1", "A2"])))
        mismatch = self.request(self.tracker_path(complete, "C"), identity="reader")
        self.assertEqual((mismatch["lines"], mismatch["totalValue"]), ([], None))
        before = self.request(path, identity="reader")
        self.assertEqual((before["costCompatibility"], before["finishedUnitCost"]), ("not_selected", None))
        self.assertEqual((before["totalValue"], before["evidenceCoveragePercent"], before["regionalEvidencePercent"]), (100, 0, 0))
        self.assertEqual(before["lines"][0]["suggestedHs"], dict(value="7318.15",
                         source=dict(documentId=complete, sheet=PRODUCT, cells=["I4", "I3"])))
        self.assertTrue(all(line["originStatus"] == "unknown" for line in before["lines"]))

        rows = [self.row(proof, 2), self.row(proof, 3)]
        linked = [self.approved_link(complete, 4 + offset, proof, row) for offset, row in enumerate(rows)]
        after = self.request(self.tracker_path(complete, "B", cost), identity="reader")
        self.assertEqual((after["costCompatibility"], after["finishedUnitCost"]["amount"],
                          after["finishedUnitCost"]["basis"]), ("revision_unconfirmed", 125, "standard_cost_per_finished_unit"))
        self.assertEqual(tuple(after[key] for key in ("totalValue", "regionalValue", "nonRegionalValue", "unknownOriginValue",
                                                     "evidenceCoveragePercent", "regionalEvidencePercent")), (100, 15, 25, 60, 40, 15))
        self.assertEqual([(line["proofLineId"], line["originStatus"], line["originCountry"]) for line in after["lines"]],
                         [(linked[0], "regional", "MX"), (linked[1], "non_regional", "CN"), (None, "unknown", None)])
        claim, = after["lines"][0]["originProofs"]
        self.assertEqual((claim["documentId"], claim["version"], claim["source"]["evidence"][0]["locator"]["range"]),
                         (proof, 1, "D2"))

        incomplete = self.request(self.tracker_path(partial, "C"), identity="reader")
        self.assertEqual(tuple(incomplete[key] for key in ("totalValue", "knownValue", "denominatorComplete",
                          "missingCostLineCount", "evidenceCoveragePercent", "regionalEvidencePercent")),
                         (None, 40, False, 1, None, None))
        self.assertTrue(all(line["originStatus"] == "unknown" for line in incomplete["lines"]))
        self.decide(proof, rows[0]["declaredOrigin"], version=1, action="reject")
        withdrawn = self.request(path, identity="reader")
        self.assertEqual(tuple(withdrawn[key] for key in ("totalValue", "regionalValue", "nonRegionalValue", "unknownOriginValue",
                                                         "evidenceCoveragePercent", "regionalEvidencePercent")), (100, 0, 25, 75, 25, 0))
        self.assertEqual((withdrawn["lines"][0]["originStatus"], withdrawn["lines"][0]["originProofs"]), ("unknown", []))


if __name__ == "__main__":
    unittest.main()
