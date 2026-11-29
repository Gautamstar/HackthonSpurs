"""Compare an exact future-start declaration's proposed and recorded use on an invented live stack."""
from urllib.parse import urlencode
from uuid import uuid4

from origin_vault_baseline import request
from origin_vault_coverage_probe import DECLARATION as PINS, IDENTITY, decisions, review_row, value
from origin_vault_fixtures import DECLARATION, FIELDS, book


def verify_future_declaration(case, received, observed_row, path):
    """An exact saved association cannot make otherwise comparable origin proof effective before G2."""
    product, revision, part, supplier, lot = "SYN-DATE-ROTOR", "R4", "SYN-DATE-PART", "SYN-DATE-SUP", "LOT-D"
    bom = received("synthetic-dated-material.xlsx", book(((product, (
        (f"{product} Invented rotor - Engineering BOM",), ("Drawing SYN-4 Rev R4 | Status: Released",), FIELDS,
        (10, part, "Invented flange", 1, "EA", 25, 25, "Invented Metals", supplier, lot),
        ("Costs in CAD per unit",),
    )),)))
    label = "Dated declaration"
    cert = received("synthetic-future-declaration.xlsx", book(((label, (
        DECLARATION, (product, revision, 10, part, "China", "Supplier Declaration", "2098-01-01", "2099-12-31",
                      "Invented Metals", supplier, lot),
    )),)))
    origin = (bom, observed_row(bom, product, 4))
    source = (cert, observed_row(cert, label, 2))
    page = request(case.reader, f"/api/documents/{cert}/observations?" + urlencode(
        dict(projectionVersion=1, rowKey=source[1])))
    row, = page["items"]
    for field, literal, cell in (("validFrom", "2098-01-01", "G2"), ("validTo", "2099-12-31", "H2")):
        observed, = [item for item in row["fields"] if item["field"] == field]
        case.assertEqual((observed["literal"], observed["normalized"]), (literal, literal))
        case.assertTrue(any(item["excerpt"] == literal and item["locator"]["range"] == cell
                            for item in observed["evidence"]))
    for left, right in ((origin, source), (source, origin)):
        view = request(case.reader, path(*left, projectionVersion=1))
        hit, = [item for item in view["suggestions"] if item["target"]["documentId"] == right[0]]
        case.assertEqual(hit["state"], "restricted")
        case.assertIn("applicability_not_yet_valid", hit["reasons"])
    inputs = decisions(request, case.admin, bom, review_row(request, case.reader, bom, product, 4), IDENTITY)
    documented = decisions(request, case.admin, cert, review_row(request, case.reader, cert, label, 2), PINS)
    line = request(case.admin, "/api/product-lines",
                   dict(operationId=str(uuid4()), source=inputs, reason="Register exact synthetic input"))
    case.assertEqual(value(request, case.reader, bom, product, revision)["documentedOriginValue"], 0)
    request(case.admin, f'/api/product-lines/{line["id"]}/links',
            dict(operationId=str(uuid4()), source=documented, reason="Record independently inspected synthetic source"))
    tracked = value(request, case.reader, bom, product, revision)
    case.assertEqual((tracked["totalValue"], tracked["documentedOriginValue"], tracked["unknownOriginValue"]),
                     (25, 0, 25), "A saved link cannot make 2098-01-01 effective today.")
    for left in (origin, source):
        saved, = request(case.reader, path(*left, projectionVersion=1))["recordedUses"]
        case.assertEqual(saved["state"], "restricted")
        case.assertIn("source_not_current", saved["reasons"])
    # Neither selecting the country nor reviewing its future date can make the interval current.
    detail = request(case.reader, f'/api/product-lines/{line["id"]}')
    comparison, = [item for item in detail["comparisons"] if item["field"] == "declaredOrigin"]
    choice, = comparison["sources"]
    case.assertFalse(choice["eligibleForReliance"])
    blocked = request(case.admin, f'/api/product-lines/{line["id"]}/reliance',
                      dict(operationId=str(uuid4()), field="declaredOrigin", revision=comparison["revision"],
                           expectedVersion=0, action="rely_on_source", assertionId=choice["assertionId"],
                           reason="Independent test: a decision cannot override an unstarted validity interval"), status=409)
    case.assertEqual(blocked["code"], "product_reliance_unavailable")
    before_review = review_row(request, case.reader, cert, label, 2)
    start = before_review["validFrom"]
    case.assertEqual((start["version"], start["source"]["rawValue"]), (0, "2098-01-01"))
    decisions(request, case.admin, cert, before_review, ("validFrom",))
    reviewed = value(request, case.reader, bom, product, revision)
    case.assertEqual((reviewed["documentedOriginValue"], reviewed["unknownOriginValue"]), (0, 25))
