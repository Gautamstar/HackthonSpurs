"""Exercise S5 navigation pins and date/value integrity against the actual native worker and PostgreSQL."""
from datetime import datetime, timezone
import unittest
from uuid import uuid4

from origin_vault_coverage_probe import review_row
from origin_vault_directory_cases import BOM, CERTIFICATE_SHEET, DECLARATION_BOOK, R1, R2, explicit_confirmed_link, observation, request, stack
from origin_vault_fixtures import certificates, clean_bom
from tracker_provenance_fixture import during_snapshot, duplicate_row, expected_row, launch, track, upload, workbook_variant


class TrackerProvenance(unittest.TestCase):
    """Do not replace the actual native worker, tracker SQL adapter, review or applicability operations."""

    def test_observation_navigation_and_cost_basis(self):
        """Protect scope/physical coordinates, immutable fingerprint navigation, and unchanged cost arithmetic."""
        self.addCleanup(stack.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
        self.admin, self.reader = launch()
        self.verify_oracle()
        date = "Cost basis date: 2030-04-09"
        split = self.admit_variant("BANDS", [9, 9], split=True, dates=(None, date))
        incomplete = self.admit_variant("MISSING", [9, None], dates=(date,))
        zero = self.admit_variant("ZERO", [0], dates=(date,))
        conflicted = self.admit_variant("CONFLICT", [2], dates=(date, "Cost basis date: 2030-05-10"))
        exact = track(self.reader, split, revision="BANDS")
        self.assertEqual((exact["totalValue"], exact["priorityIndex"]), (18, 0))
        self.assertEqual(exact["costBasisDate"], {"date": "2030-04-09",
                         "source": {"documentId": split, "sheet": R1, "cells": ["A8"]}})
        pointer = exact["lines"][0]["observation"]
        self.assertEqual(expected_row(self.reader, pointer)["items"][0]["locator"]["range"], "A4")
        rows = request(self.reader, observation(split, limit=25))["items"]
        physical = [row for row in rows if row["locator"].get("row") == 4]
        self.assertEqual({row["locator"]["range"] for row in physical}, {"A4", "L4"})
        self.assertTrue(all(row["kind"] == "material" and row["scopeKey"] is None for row in physical))
        self.assertNotEqual(pointer["rowKey"], next(row["rowKey"] for row in physical if row["locator"]["range"] == "L4"))

        partial = track(self.reader, incomplete, revision="MISSING")
        self.assertEqual((partial["totalValue"], partial["knownValue"], partial["priorityIndex"],
                          partial["costBasisDate"]["date"]), (None, 9, None, "2030-04-09"))
        no_value = track(self.reader, zero, revision="ZERO")
        self.assertEqual((no_value["totalValue"], no_value["knownValue"], no_value["priorityIndex"],
                          no_value["evidenceCoveragePercent"], no_value["costBasisDate"]["date"]), (0, 0, None, None, "2030-04-09"))
        self.assertEqual(no_value["lines"][0]["extendedCost"]["amount"], 0)
        self.assertIsNone(track(self.reader, conflicted, revision="CONFLICT")["costBasisDate"])

        stack.compose("stop", "workbook-worker")
        duplicate_row(split, pointer)
        duplicate = track(self.reader, split, revision="BANDS")
        self.assertEqual((duplicate["lines"][0]["observation"], duplicate["lines"][0]["observationIssue"]),
                         (None, "observation_ambiguous"))
        self.assertEqual((duplicate["lines"][0]["source"], duplicate["totalValue"], duplicate["priorityIndex"]),
                         (exact["lines"][0]["source"], 18, 0))
        self.verify_snapshot(incomplete)

    def admit_variant(self, revision, amounts, **shape):
        """Prepare one fresh exact fixture in the same isolated workspace."""
        return upload(self.reader, revision + ".xlsx", workbook_variant(revision, amounts, **shape))

    def verify_oracle(self):
        """Use the existing S0 two-scope native fixture and deliberately separate review from explicit proof."""
        bom = upload(self.reader, BOM, clean_bom())
        cert = upload(self.reader, DECLARATION_BOOK, certificates())
        before_day = datetime.now(timezone.utc).date().isoformat()
        before = track(self.reader, bom)
        after_day = datetime.now(timezone.utc).date().isoformat()
        self.assertTrue(before_day <= before["asOf"] <= after_day)
        self.assertEqual(before["costBasisDate"], {"date": "2026-11-01",
                         "source": {"documentId": bom, "sheet": R1, "cells": ["A12"]}})
        self.assertEqual((before["totalValue"], before["unknownOriginValue"], before["priorityIndex"]), (1000, 1000, 0))
        first = before["lines"][0]["observation"]
        self.assertEqual((first["documentId"], expected_row(self.reader, first)["items"][0]["locator"]["range"]), (bom, "A4"))
        for invalid in ({"sourceFingerprint": first["sourceFingerprint"]},
                        {"sourceFingerprint": first["sourceFingerprint"], "rowKey": first["rowKey"]},
                        {"sourceFingerprint": "A" * 64, "rowKey": first["rowKey"], "projectionVersion": first["projectionVersion"]}):
            request(self.reader, observation(bom, **invalid), status=400)
        request(None, observation(bom, rowKey=first["rowKey"], projectionVersion=first["projectionVersion"],
                                  sourceFingerprint=first["sourceFingerprint"]), status=401)
        second = track(self.reader, bom, R2, "R2")
        self.assertEqual((second["totalValue"], second["priorityIndex"], second["costBasisDate"]["source"]["cells"]),
                         (120, 0, ["A6"]))
        other = second["lines"][0]["observation"]
        self.assertEqual(expected_row(self.reader, other)["items"][0]["locator"]["sheet"], R2)
        self.assertNotEqual(other["rowKey"], first["rowKey"])
        self.assertIsNone(track(self.reader, bom, R2, "R1")["priorityIndex"])

        def remain_unknown():
            """Completing review does not publish evidence coverage or change priority."""
            self.assertEqual((track(self.reader, bom)["priorityIndex"], track(self.reader, bom)["evidenceCoveragePercent"]), (0, 0))

        explicit_confirmed_link(self.admin, self.reader, {BOM: bom, DECLARATION_BOOK: cert}, remain_unknown)
        linked = track(self.reader, bom)
        self.assertEqual((linked["totalValue"], linked["unknownOriginValue"], linked["regionalEvidencePercent"],
                          linked["evidenceCoveragePercent"], linked["priorityIndex"]), (1000, 310.2, 68.98, 68.98, 1))
        self.assertEqual(expected_row(self.reader, linked["lines"][1]["observation"])["items"][0]["locator"]["range"], "A5")
        self.assertEqual(track(self.reader, bom, R2, "R2")["unknownOriginValue"], 120)
        claim = review_row(request, self.reader, cert, CERTIFICATE_SHEET, 2)["declaredOrigin"]
        request(self.admin, f'/api/documents/{cert}/reviews/{claim["assertionId"]}/decisions',
                {"operationId": str(uuid4()), "expectedVersion": 1, "action": "reject", "reason": "Synthetic withdrawal"})
        remain_unknown()

    def verify_snapshot(self, receipt):
        """Prove an in-flight read uses its older snapshot but later pinned navigation fails closed, without rewriting sources."""
        before = track(self.reader, receipt, revision="MISSING")
        pointer = before["lines"][0]["observation"]
        self.assertIsNotNone(pointer)
        captured = during_snapshot(self.reader, receipt, "MISSING")
        self.assertEqual(captured["lines"][0]["observation"], pointer, "The blob and target search must share a snapshot.")
        after = track(self.reader, receipt, revision="MISSING")
        line = after["lines"][0]
        self.assertEqual((line["observation"], line["observationIssue"], line["extendedCost"], line["source"]),
                         (None, "observation_unavailable", before["lines"][0]["extendedCost"], before["lines"][0]["source"]))
        for supplied in (pointer, pointer | {"sourceFingerprint": "0" * 64}):
            rejected = expected_row(self.reader, supplied, status=409)
            self.assertEqual(rejected["code"], "observation_version_changed")
            self.assertNotIn("items", rejected)
        unpinned = request(self.reader, observation(receipt, rowKey=pointer["rowKey"], projectionVersion=pointer["projectionVersion"]))
        self.assertEqual(unpinned["items"][0]["rowKey"], pointer["rowKey"])


if __name__ == "__main__":
    unittest.main(verbosity=2)
