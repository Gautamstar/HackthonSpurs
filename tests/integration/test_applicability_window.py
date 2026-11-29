"""Exact recorded versus unrecorded application windows on isolated invented documents and PostgreSQL."""
import unittest
from uuid import UUID, uuid4

from observation_test_environment import configure, stack, terminal_run, wait_for
from origin_vault_baseline import bootstrap_reader, request, upload
from origin_vault_coverage_probe import DECLARATION as REVIEWED, IDENTITY, decisions, review_row
from origin_vault_fixtures import DECLARATION, FIELDS, XLSX, book
from test_applicability import observed_row, path, received


def bom(product):
    """Supply one source input with an exact printed engineering scope and known physical row."""
    return book(((product, (
        (f"{product} Invented assembly - Engineering BOM",), ("Drawing SYN-A Rev R1 | Status: Released",),
        FIELDS, (10, f"{product}-PIN", "Invented pin", 2, "EA", 10, 20, "Fictive source", "SYN-VEND", "L-A"),
        ("Costs in CAD per unit",),
    )),))


def claim(product):
    """Supply a declaration with independent physical matching keys and a known interval."""
    return (product, "R1", 10, f"{product}-PIN", "Mexico", "Supplier Declaration",
            "2026-01-01", "2099-12-31", "Fictive source", "SYN-VEND", "L-A")


def declarations(product, sheet, count=1):
    """Repeat a physical candidate as distinct rows rather than collapsing equal literals."""
    return book(((sheet, (DECLARATION,) + (claim(product),) * count),))


def physical_key(receipt, sheet, row, column):
    """Resolve exactly one source block by its independently known sheet, row and first column."""
    key = stack.sql(f"""
        SELECT row_key FROM document_observation_rows WHERE document_id='{receipt}'
          AND locator->>'sheet'='{sheet}' AND locator->>'row'='{row}' AND locator->>'column'='{column}';
        """)
    assert key and "\n" not in key, (sheet, row, column)
    return key


class ApplicabilityWindowIntegration(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start a disposable real API, database and local workbook worker."""
        configure()
        cls.addClassCleanup(stack.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
        stack.compose("up", "--build", "-d", "--wait", "api", "workbook-worker")
        stack.DocumentsAPI.ready()
        cls.admin, cls.reader = stack.DocumentsAPI.cookie, bootstrap_reader()

    def proof_line(self, product):
        """Create one administrator-reviewed reference for the exact physical input."""
        receipt = received(product + ".xlsx", bom(product))
        anchor = review_row(request, self.reader, receipt, product, 4)
        reference = decisions(request, self.admin, receipt, anchor, IDENTITY)
        line = request(self.admin, "/api/product-lines",
                       dict(operationId=str(uuid4()), source=reference, reason="Exact invented reference"))
        return receipt, observed_row(receipt, product, 4), line["id"]

    def link(self, line, receipt, sheet, column=1):
        """Explicitly review the selected declaration block and link only its cited assertion versions."""
        if column == 1 and sheet != "Two sibling blocks":
            row = review_row(request, self.reader, receipt, sheet, 2)
        else:
            row, offset = {}, 0
            while offset is not None:
                page = request(self.reader, f"/api/documents/{receipt}/reviews?offset={offset}&limit=50")
                for item in page["items"]:
                    location = item.get("workbookRow", {})
                    if (location.get("sheet"), location.get("row"), location.get("firstColumn")) == (sheet, 2, column):
                        row[item["source"]["field"]] = item
                offset = page["nextOffset"]
        refs = decisions(request, self.admin, receipt, row, REVIEWED)
        return request(self.admin, f"/api/product-lines/{line}/links",
                       dict(operationId=str(uuid4()), source=refs, reason="Explicit synthetic relation"))

    def view(self, receipt, row):
        """Read the exact current source without changing the saved proof ledger."""
        return request(self.reader, path(receipt, row, projectionVersion=1))

    def test_twenty_excludes_first_recorded_and_unusable_identity_before_counting(self):
        """Reject false caps from one recorded row and one identity with repeated occurrences."""
        product, sheet = "SYN-WINDOW-A", "Window claims"
        material, source, line = self.proof_line(product)
        certificate = received("window-claims.xlsx", declarations(product, sheet, 22))
        self.link(line, certificate, sheet)
        recorded = observed_row(certificate, sheet, 2)
        duplicate_identity = observed_row(certificate, sheet, 23)
        # This isolated negative control represents two literal values for the same identity field.
        stack.sql(f"""
            INSERT INTO document_observation_fields (document_id,projection_version,row_key,ordinal,
                field_name,literal,normalized,unit,source_status,evidence)
            SELECT document_id,projection_version,row_key,99,field_name,literal,normalized,unit,source_status,evidence
            FROM document_observation_fields WHERE document_id='{certificate}' AND row_key='{duplicate_identity}'
                AND field_name='partId';
            """)
        expected = [(certificate, observed_row(certificate, sheet, physical)) for physical in range(3, 23)]
        twenty = self.view(material, source)
        self.assertFalse(twenty["truncated"])
        self.assertEqual(twenty["lookupState"], "searched")
        self.assertEqual([(item["target"]["documentId"], item["target"]["rowKey"]) for item in twenty["suggestions"]],
                         expected)
        self.assertEqual([use["target"]["rowKey"] for use in twenty["recordedUses"]], [recorded])

        extra = received("window-addition.xlsx", declarations(product, "One more"))
        total = expected + [(extra, observed_row(extra, "One more", 2))]
        bounded = [item for _, item in sorted(enumerate(total), key=lambda pair: (UUID(pair[1][0]), pair[0]))][:20]
        limited = self.view(material, source)
        self.assertEqual((limited["lookupState"], limited["truncated"]), ("limited", True))
        self.assertEqual([(item["target"]["documentId"], item["target"]["rowKey"]) for item in limited["suggestions"]],
                         bounded)
        self.assertEqual(limited, self.view(material, source))

    def test_recorded_prefix_does_not_reclassify_remaining_links_or_erase_siblings(self):
        """Inspect a twenty-of-twenty-one saved window and leave the separately observed sibling unconfirmed."""
        product, sheet = "SYN-WINDOW-B", "Two sibling blocks"
        material, source, line = self.proof_line(product)
        contents = book(((sheet, (DECLARATION + (None,) + DECLARATION,
                                  claim(product) + (None,) + claim(product))),))
        certificate = received("window-blocks.xlsx", contents)
        self.link(line, certificate, sheet, column=1)
        left = physical_key(certificate, sheet, 2, 1)
        right = physical_key(certificate, sheet, 2, len(DECLARATION) + 2)
        # Upload the remaining invented receipts together so the worker can drain them in one batch.
        others = []
        for i in range(20):
            other_sheet = f"Saved source {i:02}"
            status, _, accepted = upload(self.admin, f"window-saved-{i}.xlsx", XLSX,
                                          declarations(product, other_sheet), str(uuid4()))
            self.assertEqual(status, 202)
            others.append((accepted["id"], other_sheet))
        wait_for(lambda: all(terminal_run(receipt) for receipt, _ in others))
        for receipt, other_sheet in others:
            self.link(line, receipt, other_sheet)

        forward = self.view(material, source)
        self.assertEqual((len(forward["recordedUses"]), forward["truncated"], forward["lookupState"]),
                         (20, True, "searched"))
        self.assertEqual([(item["target"]["documentId"], item["target"]["rowKey"]) for item in forward["suggestions"]],
                         [(certificate, right)])
        left_view, right_view = (self.view(certificate, key) for key in (left, right))
        self.assertEqual([use["target"]["rowKey"] for use in left_view["recordedUses"]], [source])
        self.assertEqual(left_view["suggestions"], [])
        self.assertEqual(right_view["recordedUses"], [])
        self.assertEqual([item["target"]["rowKey"] for item in right_view["suggestions"]], [source])
        self.assertEqual(stack.sql("SELECT count(*) FROM private_product_links WHERE line_id = '" + line + "';"), "21")


if __name__ == "__main__":
    unittest.main(verbosity=2)
