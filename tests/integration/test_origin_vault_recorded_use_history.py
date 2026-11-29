"""Verify duplicate link rejection and show that a newer identical approval cannot revive a pinned authority."""
from contextlib import ExitStack
import unittest
from uuid import uuid4

from origin_vault_coverage_probe import review_row, value
from origin_vault_directory_cases import (
    BOM, CERTIFICATE_SHEET, DECLARATION_BOOK, R1, applicability, authority_counts, exact_row,
    explicit_confirmed_link, request, start_workspace,
)


def verify():
    """Use exact source rows, reject a duplicate and preserve the historical relationship after new versions."""
    with ExitStack() as done:
        admin, reader, docs = start_workspace(done.callback)
        bom, certificate = docs[BOM], docs[DECLARATION_BOOK]
        source = exact_row(reader, certificate, CERTIFICATE_SHEET, 2)
        target = exact_row(reader, bom, R1, 4)
        routes = ((applicability(certificate, source["rowKey"]), target["rowKey"]),
                  (applicability(bom, target["rowKey"]), source["rowKey"]))
        assert authority_counts() == "0/0/0/0"

        def reviewed_only():
            """Check that approval writes alone do not create an observed use or previously unknown coverage."""
            assert all(not request(reader, url)["recordedUses"] for url, _ in routes)
            assert value(request, reader, bom, R1, "R1")["evidenceCoveragePercent"] == 0

        line, link, pins = explicit_confirmed_link(admin, reader, docs, reviewed_only)
        link_data = dict(operationId=str(uuid4()), source=dict(documentId=certificate, assertions=pins),
                         reason="Same synthetic source with independent operation key")
        result = request(admin, f"/api/product-lines/{line}/links", link_data, status=409)
        assert result["code"] == "product_link_conflict"
        assert authority_counts() == "13/1/1/0"

        def prove_state(expected, percentage):
            """Retain the original link, exact counterpart and pinned versions bidirectionally at each checkpoint."""
            before = authority_counts()
            got = value(request, reader, bom, R1, "R1")
            tracker = (got["totalValue"], got["evidenceCoveragePercent"], got["regionalEvidencePercent"])
            print(f"Tracker total/value share/regional share = {tracker} (expected 1000/{percentage}/{percentage})",
                  flush=True)
            for url, counterpart in routes:
                use, = request(reader, url)["recordedUses"]
                print(f"Applicability {use['state']} reasons={use['reasons']} pinned versions="
                      f"{[item['version'] for item in use['sourceAssertions']]}", flush=True)
                assert (use["linkId"], use["lineId"], use["target"]["rowKey"], use["state"]) == (link, line, counterpart, expected)
                assert use["sourceAssertions"] == pins
                if expected == "historical":
                    assert "applicability_source_version_changed" in use["reasons"]
            assert before == authority_counts()
            assert tracker == (1000, percentage, percentage), tracker

        prove_state("usable", 68.98)
        history = review_row(request, reader, certificate, CERTIFICATE_SHEET, 2)
        origin = history["declaredOrigin"]["assertionId"]
        path = f"/api/documents/{certificate}/reviews/{origin}/decisions"
        for previous, action in ((1, "reject"), (2, "accept")):
            revised = request(admin, path, dict(operationId=str(uuid4()), expectedVersion=previous, action=action,
                                                reason=f"Independent synthetic {action} at version {previous + 1}"))
            assert revised["version"] == previous + 1
            print(f"Review action {action}, version {revised['version']}, ledger {authority_counts()}", flush=True)
            prove_state("historical", 0)
        assert authority_counts() == "15/1/1/0"
        print("Duplicate refused; usable 68.98% → historical 0% after withdrawal → still historical 0% after v3 reapproval.")


class OriginVaultRecordedUseHistory(unittest.TestCase):
    def test_reapproval_does_not_revive_version_pinned_use(self):
        """Reject a duplicate and ensure a later same-value review leaves legacy tracker and applicability historical."""
        verify()


if __name__ == "__main__":
    unittest.main(verbosity=2)
