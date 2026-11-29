"""Observe actual PostgreSQL, reader and HTTP receipt applicability against invented originals only."""
import unittest
import uuid
from urllib.parse import urlencode

from applicability_paired_origin import verify_paired_origins
from applicability_future_origin import verify_future_declaration
from observation_test_environment import configure, wait_for, wait_for_reading
from origin_vault_baseline import bootstrap_reader, request, upload
from origin_vault_coverage_probe import DECLARATION as REVIEWED, IDENTITY, decisions, review_row, value
from origin_vault_fixtures import DECLARATION, FIELDS, PRODUCT, XLSX, ambiguous_book, book, certificates, clean_bom
import test_document_api as stack
from workspace_client import api_json

SHEET = "Synthetic declaration"
OTHER = "SYNTH-ROTOR-02"


def received(name, source, media=XLSX):
    """Publish exact synthetic bytes through the local Worker and wait for the persisted projection."""
    status, _, payload = upload(stack.DocumentsAPI.cookie, name, media, source, str(uuid.uuid4()))
    assert status == 202, status
    receipt = str(uuid.UUID(payload["id"]))
    wait_for_reading(receipt)
    wait_for(lambda: stack.sql(f"""
        SELECT 1 FROM document_observation_runs WHERE document_id = '{receipt}' AND queue_state = 'terminal';
        """) == "1")
    return receipt


def observed_row(receipt, sheet, row):
    """Locate one selected physical row after projection; fixture offsets are independent of generated keys."""
    key = stack.sql(f"""
        SELECT row_key FROM document_observation_rows WHERE document_id = '{receipt}'
          AND locator->>'sheet' = '{sheet}' AND locator->>'row' = '{row}';
        """)
    assert key and "\n" not in key
    return key


def path(receipt, key, **args):
    """Build an exact URL with the row key encoded as a query parameter, preserving its slashes."""
    return f"/api/documents/{receipt}/applicability?" + urlencode({"rowKey": key, **args})


class ApplicabilityIntegration(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Run a disposable native-only origin-vault stack without provider configuration."""
        configure()
        cls.addClassCleanup(stack.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
        stack.compose("up", "--build", "-d", "--wait", "api", "workbook-worker")
        stack.DocumentsAPI.ready()
        cls.admin = stack.DocumentsAPI.cookie
        cls.reader = bootstrap_reader()
        cls.bom = received("fixture-bom.xlsx", clean_bom())
        cls.declaration = received("fixture-matching.xlsx", certificates())
        cls.expired = received("fixture-historical.xlsx", ambiguous_book())
        cls.different = received("fixture-sibling.xlsx", book((("Different synthetic claim", (
            DECLARATION,
            (PRODUCT, "R3", 10, "SYN-FLANGE", "China", "Supplier Declaration",
             "2026-01-01", "2099-12-31", "Fictive Metals", "SYN-MET-9", "L-Z"),
        )),)))
        cls.input_key = observed_row(cls.bom, PRODUCT, 4)
        cls.cert_key = observed_row(cls.declaration, SHEET, 2)
        cls.input_path = path(cls.bom, cls.input_key, projectionVersion=1)
        cls.cert_path = path(cls.declaration, cls.cert_key, projectionVersion=1)

    def test_a_private_bidirectional_choices_and_stale_recorded_use(self):
        """Never equate suggested identity, review, recorded use or current origin credit."""
        public = request(None, self.input_path, status=401)
        self.assertEqual(public["code"], "authentication_required")
        self.assertEqual(request(self.reader, path(self.bom, self.input_key, projectionVersion=2), status=409)["code"],
                         "observation_version_changed")
        self.assertEqual(request(self.reader, path(self.bom, self.input_key, projectionVersion=0), status=400)["code"],
                         "invalid_observation_query")
        self.assertEqual(request(self.reader, path(self.bom, "made/up"), status=404)["code"], "observation_row_not_found")
        before = self.ledger_count()
        forward = request(self.reader, self.input_path)
        self.assertEqual(forward["recordedUses"], [])
        self.assertFalse(forward["truncated"])
        self.assertEqual(forward["lookupState"], "searched")
        self.assertEqual(forward["source"]["trackerScope"],
                         {"bomReceiptId": self.bom, "productKey": PRODUCT, "revision": "R1"})
        self.assertRegex(forward["source"]["sourceFingerprint"], r"^[0-9a-f]{64}$")
        by_id = {item["target"]["documentId"]: item for item in forward["suggestions"]}
        self.assertEqual(set(by_id), {self.declaration, self.expired, self.different})
        clean = by_id[self.declaration]
        self.assertEqual((clean["target"]["rowKey"], clean["state"]), (self.cert_key, "candidate"))
        self.assertIn("applicability_unconfirmed", clean["reasons"])
        part = next(item for item in clean["checks"] if item["field"] == "partId")
        self.assertTrue(part["equal"])
        self.assertEqual((part["source"][0]["locator"]["range"], part["target"][0]["locator"]["range"]), ("B4", "D2"))
        self.assertIn("applicability_expired", by_id[self.expired]["reasons"])
        self.assertEqual(by_id[self.expired]["state"], "restricted")
        self.assertTrue({"applicability_lot_mismatch", "applicability_revision_mismatch", "applicability_supplier_mismatch"}
                        <= set(by_id[self.different]["reasons"]))
        reverse = request(self.admin, self.cert_path)
        match, = reverse["suggestions"]
        self.assertEqual(match["target"]["rowKey"], self.input_key)
        self.assertEqual(match["target"]["trackerScope"]["revision"], "R1")
        self.assertEqual(self.ledger_count(), before)

        base_fields = review_row(request, self.reader, self.bom, PRODUCT, 4)
        claim_fields = review_row(request, self.reader, self.declaration, SHEET, 2)
        base = decisions(request, self.admin, self.bom, base_fields, IDENTITY)
        claims = decisions(request, self.admin, self.declaration, claim_fields, REVIEWED)
        self.assertEqual(request(self.reader, self.cert_path)["recordedUses"], [])
        line = request(self.admin, "/api/product-lines",
                       dict(operationId=str(uuid.uuid4()), source=base, reason="Exact invented reference"))
        link = request(self.admin, f'/api/product-lines/{line["id"]}/links',
                       dict(operationId=str(uuid.uuid4()), source=claims, reason="Explicit invented relation"))
        link_id = link["links"][0]["id"]
        for url, target_key in ((self.cert_path, self.input_key), (self.input_path, self.cert_key)):
            actual = request(self.reader, url)
            use, = actual["recordedUses"]
            self.assertEqual((use["linkId"], use["lineId"], use["state"], use["target"]["rowKey"]),
                             (link_id, line["id"], "usable", target_key))
            self.assertEqual(use["sourceAssertions"], claims["assertions"])
            self.assertEqual(use["trackerScope"]["revision"], "R1")
        r2 = observed_row(self.bom, OTHER, 4)
        self.assertEqual(request(self.reader, path(self.bom, r2))["recordedUses"], [])
        self.assertEqual(value(request, self.reader, self.bom, PRODUCT, "R1")["evidenceCoveragePercent"], 68.98)

        claim = claim_fields["declaredOrigin"]["assertionId"]
        request(self.admin, f"/api/documents/{self.declaration}/reviews/{claim}/decisions",
                dict(operationId=str(uuid.uuid4()), expectedVersion=1, action="reject", reason="Synthetic withdrawal"))
        after = self.ledger_count()
        for url in (self.cert_path, self.input_path):
            status, headers, actual = api_json(stack.DocumentsAPI.base, url, cookie=self.reader)
            self.assertEqual((status, headers.get("Cache-Control")), (200, "no-store"))
            use, = actual["recordedUses"]
            self.assertEqual((use["linkId"], use["state"]), (link_id, "historical"))
            self.assertIn("applicability_source_version_changed", use["reasons"])
        self.assertEqual(self.ledger_count(), after)
        verify_paired_origins(self, received, observed_row, path)

    def test_d_future_document_is_not_current_proof(self):
        """Do not count a private declaration before its own independently printed validity start."""
        verify_future_declaration(self, received, observed_row, path)

    def test_b_reports_truncation_instead_of_claiming_complete_matches(self):
        """Limit a crowded exact-key search and disclose that unseen competitors remain."""
        row = (PRODUCT, "R1", 10, "SYN-FLANGE", "Mexico", "Supplier Declaration",
               "2026-01-01", "2099-12-31", "Fictive Metals", "SYN-MET-1", "L-A")
        received("crowded-synthetic.xlsx", book((("Crowded declaration", (DECLARATION,) + (row,) * 22),)))
        forward = request(self.reader, self.input_path)
        self.assertTrue(forward["truncated"])
        self.assertEqual(forward["lookupState"], "limited")
        self.assertGreater(len(forward["suggestions"]), 0)
        self.assertLessEqual(len(forward["suggestions"]), 20)
        self.assertNotIn("candidate", {item["state"] for item in forward["suggestions"]})

    def test_c_same_receipt_separate_scope_and_unscoped_material(self):
        """Different sheets may match; a material without a tracker can suggest but never give proof."""
        product, certificate = "SYN-LOCAL-X", "Local scope"
        receipt = received("invented-separate-sheets.xlsx", book((
            (product, (
                (f"{product} Invented unit - Engineering BOM",), ("Drawing SYN-LX Rev R7 | Status: Released",),
                FIELDS, (10, "PART-X", "Invented line", 1, "EA", 35, 35, "Same name", "SUP-X", "LOT-X"),
                ("Costs in CAD per unit",)
            )),
            (certificate, (DECLARATION,
                (product, "R7", 10, "PART-X", "Mexico", "Supplier Declaration",
                 "2026-01-01", "2099-12-31", "Same name", "SUP-X", "LOT-X"))),
        )))
        input_key = observed_row(receipt, product, 4)
        claim_key = observed_row(receipt, certificate, 2)
        for current, other in ((input_key, claim_key), (claim_key, input_key)):
            result = request(self.reader, path(receipt, current))
            suggestion, = result["suggestions"]
            self.assertEqual((suggestion["target"]["documentId"], suggestion["target"]["rowKey"], suggestion["state"]),
                             (receipt, other, "candidate"))
            self.assertEqual(result["recordedUses"], [])

        lookup_csv = received("invented-material.csv",
            b"Product,Revision,Line,Part,Lot,Supplier ID,Qty,Unit\nSYN-LOCAL-X,R7,10,PART-X,LOT-X,SUP-X,1,EA\n",
            "text/csv")
        by_name = received("invented-name-only.csv", b"Part,Qty,Supplier\nPART-X,1,Same name\n", "text/csv")
        for item, expected in ((lookup_csv, "searched"), (by_name, "insufficient_identity")):
            key = stack.sql(f"""
                SELECT row_key FROM document_observation_rows WHERE document_id = '{item}'
                    AND locator->>'row' = '2' AND kind = 'material';
                """)
            self.assertTrue(key)
            case = request(self.reader, path(item, key))
            self.assertIsNone(case["source"]["trackerScope"])
            self.assertEqual((case["lookupState"], case["recordedUses"]), (expected, []))
            if expected == "searched":
                match, = case["suggestions"]
                self.assertEqual((match["target"]["rowKey"], match["state"]), (claim_key, "restricted"))
                self.assertIn("applicability_scope_unconfirmed", match["reasons"])
            else:
                self.assertEqual(case["suggestions"], [])

    def ledger_count(self):
        """Return counts of private mutations so evidence requests can prove they did not write."""
        return stack.sql("""
            SELECT (SELECT count(*) FROM candidate_review_decisions), (SELECT count(*) FROM private_product_lines),
                (SELECT count(*) FROM private_product_links), (SELECT count(*) FROM private_product_reliance);
            """)


if __name__ == "__main__":
    unittest.main(verbosity=2)
