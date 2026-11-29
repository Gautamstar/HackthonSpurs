"""Exercise exact suggestion capacity, excluding real recorded links before any candidate limit."""
import unittest
from uuid import UUID, uuid4

from observation_test_environment import terminal_run, wait_for
from origin_vault_baseline import admit
from origin_vault_coverage_probe import IDENTITY, decisions, review_row
from origin_vault_directory_cases import (
    applicability, authority_counts, exact_row, observation, read_pages, request, start_workspace,
)
from origin_vault_fixtures import FIELDS, XLSX, book

DECLARATION_SHEET = "Independent lot scope"
LOT_AUTHORITY = ("partId", "lotId", "supplierId", "declaredOrigin", "documentType", "validTo")
FIRST_MATERIAL = 4
WINDOW = 20


def case_originals(slug, material_count):
    """Derive physically ordered source rows and one independent lot declaration for the invented slug."""
    product, part, lot, supplier = (f"SYN-{key}-{slug}" for key in ("PRODUCT", "PART", "LOT", "SUP"))
    inputs = tuple((10 + i, part, f"Invented distinct input {i}", 1, "EA", 5, 5, "Synthetic supplier", supplier, lot)
                   for i in range(material_count))
    bom = book(((product, ((f"{product} Window test - Engineering BOM",),
                          ("Drawing SYN-WINDOW Rev R1 | Status: Released",), FIELDS, *inputs,
                          ("Costs in CAD per unit",))),))
    declaration = book(((DECLARATION_SHEET, (
        ("Part", "Lot", "Supplier ID", "Country of Origin", "Document Type", "Valid From", "Valid To"),
        (part, lot, supplier, "Mexico", "Supplier Declaration", "2026-01-01", "2099-12-31"),
    )),))
    return product, bom, declaration


def admit_case(reader, slug, material_count):
    """Upload actual originals and wait for the local worker, without replacing identifiers or seeding SQL."""
    product, bom, declaration = case_originals(slug, material_count)
    receipts = [str(UUID(admit(f"{slug}-{role}.xlsx", XLSX, payload, reader)))
                for role, payload in (("bom", bom), ("declared", declaration))]
    wait_for(lambda: all(terminal_run(receipt) for receipt in receipts))
    return product, *receipts


def material_keys(reader, bom, product, count):
    """Map genuine observation identities by native row, checking a complete original population."""
    keys = {row["locator"]["row"]: row["rowKey"]
            for row in read_pages(reader, observation(bom), limit=5)
            if row["kind"] == "material" and row["locator"]["sheet"] == product}
    expected = set(range(FIRST_MATERIAL, FIRST_MATERIAL + count))
    assert keys.keys() == expected and len(set(keys.values())) == count, (keys, expected)
    return keys


def recorded_link(admin, reader, bom, product, position, approval):
    """Create one real baseline and explicit source link on the specified physical material."""
    baseline = decisions(request, admin, bom, review_row(request, reader, bom, product, position), IDENTITY)
    ref = request(admin, "/api/product-lines", dict(operationId=str(uuid4()), source=baseline,
                                                  reason="Verified unique native fixture input"))
    assert (ref["location"]["sheet"], ref["location"]["row"]) == (product, position)
    linked = request(admin, f'/api/product-lines/{ref["id"]}/links',
                     dict(operationId=str(uuid4()), source=approval, reason="Explicit synthetic lot-only use"))
    link, = linked["links"]
    return link["id"]


def source_case(admin, reader, slug, count):
    """Return admitted BOM keys, exactly cited declaration URI and current lot-scoped source approval."""
    product, bom, declaration = admit_case(reader, slug, count)
    keys = material_keys(reader, bom, product, count)
    chosen = exact_row(reader, declaration, DECLARATION_SHEET, 2)
    approval = decisions(request, admin, declaration, review_row(request, reader, declaration, DECLARATION_SHEET, 2),
                         LOT_AUTHORITY)
    return product, bom, keys, applicability(declaration, chosen["rowKey"]), approval


class OriginVaultSuggestionWindow(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Configure a disposable reader-enabled stack like the frozen S2 suite."""
        cls.admin, cls.reader, _ = start_workspace(cls.addClassCleanup)

    def snapshot(self, url):
        """Read with a reader and independently prove that the lookup did not create any authority."""
        before = authority_counts()
        view = request(self.reader, url)
        self.assertEqual(before, authority_counts())
        return view

    def test_exact_twenty_and_limited_twenty_use_the_unrecorded_population(self):
        """For both endpoint ranks, require 20 unique suggestions and truncation only beyond 20 new inputs."""
        for available in (20, 21, 22):
            for linked_first in (True, False):
                with self.subTest(unrecorded=available, linked_first=linked_first):
                    slug = f"{available}-{'FIRST' if linked_first else 'LAST'}"
                    product, bom, keys, url, approval = source_case(self.admin, self.reader, slug, available + 1)
                    linked_position = min(keys) if linked_first else max(keys)
                    recorded = recorded_link(self.admin, self.reader, bom, product, linked_position, approval)
                    view = self.snapshot(url)
                    only, = view["recordedUses"]
                    self.assertEqual((only["linkId"], only["target"]["documentId"], only["target"]["rowKey"]),
                                     (recorded, bom, keys[linked_position]))
                    expected = {key for row, key in keys.items() if row != linked_position}
                    targets = [(s["target"]["documentId"], s["target"]["rowKey"]) for s in view["suggestions"]]
                    self.assertEqual(len(targets), WINDOW)
                    self.assertEqual(len(set(targets)), WINDOW)
                    self.assertTrue(set(targets) <= {(bom, key) for key in expected})
                    self.assertEqual(view["truncated"], available > WINDOW)
                    self.assertEqual(view["lookupState"], "limited" if available > WINDOW else "searched")
                    self.assertTrue(all(x["state"] == "ambiguous" for x in view["suggestions"]))

    def test_hidden_recorded_use_is_not_a_suggestion(self):
        """A capped recorded-use list must never promote its omitted known target to a suggestion."""
        product, bom, keys, url, approval = source_case(self.admin, self.reader, "HISTORY", 43)
        split = FIRST_MATERIAL + 21
        all_links = {recorded_link(self.admin, self.reader, bom, product, row, approval): keys[row]
                     for row in range(FIRST_MATERIAL, split)}
        self.assertEqual(len(all_links), 21)
        view = self.snapshot(url)
        recorded = {entry["linkId"]: entry["target"]["rowKey"] for entry in view["recordedUses"]}
        self.assertEqual(len(view["recordedUses"]), 20)
        self.assertEqual(len(recorded), 20)
        self.assertTrue(recorded.items() <= all_links.items())
        self.assertTrue(view["truncated"])
        omitted = set(all_links.values()) - set(recorded.values())
        self.assertEqual(len(omitted), 1)
        targets = [(item["target"]["documentId"], item["target"]["rowKey"]) for item in view["suggestions"]]
        unlinked = {(bom, key) for row, key in keys.items() if row >= split}
        self.assertEqual(len(unlinked), 22)
        with self.subTest(boundary="exclude hidden authority"):
            self.assertTrue(set(targets) <= unlinked,
                            f"Suggestions incorrectly contain known recorded uses: {set(targets) - unlinked}")
        with self.subTest(boundary="retain twenty unlinked"):
            self.assertEqual((len(targets), len(set(targets))), (WINDOW, WINDOW))
            self.assertEqual(view["lookupState"], "limited")


if __name__ == "__main__":
    unittest.main(verbosity=2)
