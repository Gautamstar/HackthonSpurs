"""Independently annotated bidirectional declared-origin comparisons for the real applicability suite."""
from applicability_origin_authority import verify_authority
from origin_vault_baseline import request
from origin_vault_coverage_probe import value
from origin_vault_fixtures import DECLARATION, FIELDS, book

PRODUCT = "SYN-ARCH-ROTOR"
SHEET = "Invented declarations"
REVISION = "R5"


def verify_paired_origins(case, received, observed_row, path):
    """Run inside the suite's existing real fixture and verify any comparison leaves authority untouched."""
    bom = received("invented-origin-material.xlsx", book(((PRODUCT, (
        (f"{PRODUCT} Invented rotor - Engineering BOM",), ("Drawing SYN-R5 Rev R5 | Status: Released",),
        FIELDS + ("Country of Origin",),
        (10, "SYN-ARCH-PART", "Invented flange", 1, "EA", 25, 25, "Fictive Metals",
         "SYN-ARCH-SUP", "SYN-ARCH-LOT", "Canada"),
        ("Costs in CAD per unit",),
    )),)))
    declarations = received("invented-origin-pair.xlsx", book(((SHEET, (
        DECLARATION,
        (PRODUCT, REVISION, 10, "SYN-ARCH-PART", "China", "Supplier Declaration",
         "2000-01-01", "2099-12-31", "Fictive Metals", "SYN-ARCH-SUP", "SYN-ARCH-LOT"),
        (PRODUCT, REVISION, 10, "SYN-ARCH-PART", "Canada", "Supplier Declaration",
         "2000-01-01", "2099-12-31", "Fictive Metals", "SYN-ARCH-SUP", "SYN-ARCH-LOT")
    )),)))
    material = (bom, observed_row(bom, PRODUCT, 4))
    counter = (declarations, observed_row(declarations, SHEET, 2))
    agreement = (declarations, observed_row(declarations, SHEET, 3))
    before = case.ledger_count()
    original = (PRODUCT, "K4", "Canada")
    conflict_value = (SHEET, "E2", "China")
    agreeing_value = (SHEET, "E3", "Canada")
    for source, target, equal, left, right in (
        (material, counter, False, original, conflict_value),
        (counter, material, False, conflict_value, original),
        (material, agreement, True, original, agreeing_value),
        (agreement, material, True, agreeing_value, original),
    ):
        view = request(case.reader, path(*source, projectionVersion=1))
        case.assertEqual((view["recordedUses"], view["lookupState"]), ([], "searched"))
        hit, = [item for item in view["suggestions"]
                if (item["target"]["documentId"], item["target"]["rowKey"]) == target]
        case.assertEqual(hit["state"], "candidate" if equal else "restricted")
        case.assertEqual("applicability_origin_conflict" in hit["reasons"], not equal)
        case.assertIn("applicability_unconfirmed", hit["reasons"])
        check, = [entry for entry in hit["checks"] if entry["field"] == "declaredOrigin"]
        case.assertEqual((check["equal"], cite(check["source"]), cite(check["target"])), (equal, left, right))
    case.assertEqual(case.ledger_count(), before)
    coverage = value(request, case.reader, bom, PRODUCT, REVISION)
    case.assertEqual((coverage["totalValue"], coverage["evidenceCoveragePercent"]), (25, 0))
    expired = received("invented-origin-expired.xlsx", book(((SHEET, (
        DECLARATION, (PRODUCT, REVISION, 10, "SYN-ARCH-PART", "China", "Supplier Declaration",
                      "2000-01-01", "2001-01-01", "Fictive Metals", "SYN-ARCH-SUP", "SYN-ARCH-LOT"),
    )),)))
    verify_authority(case, path, material, counter, (expired, observed_row(expired, SHEET, 2)),
                     (PRODUCT, REVISION, SHEET))


def cite(items):
    """Take the exact source value, and reject substituted headings or additional citations for this pair."""
    evidence, = items
    return evidence["locator"]["sheet"], evidence["locator"]["range"], evidence["excerpt"]
