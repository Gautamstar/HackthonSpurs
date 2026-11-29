"""Verify a legacy saved association never supplies conflicted documentary value without a separate choice."""
import uuid
from urllib.parse import urlencode

from origin_vault_baseline import request
from origin_vault_coverage_probe import DECLARATION, IDENTITY, decisions, review_row


def verify_authority(case, path, material, counter, expired, context):
    """Drive the real legacy commands from prior reviewed evidence to conflict, reliance and withdrawal."""
    product, revision, sheet = context
    bom, _ = material
    certificate, _ = counter
    selection = "/api/product-lines/tracker?" + urlencode(dict(bomReceiptId=bom, productKey=product, revision=revision))
    base_fields = review_row(request, case.reader, bom, product, 4)
    claim_fields = review_row(request, case.reader, certificate, sheet, 2)
    base = decisions(request, case.admin, bom, base_fields, IDENTITY)
    claims = decisions(request, case.admin, certificate, claim_fields, DECLARATION)
    line = request(case.admin, "/api/product-lines",
                   dict(operationId=operation(), source=base, reason="Exact invented baseline with separately unreviewed origin"))
    product_path = f'/api/product-lines/{line["id"]}'
    coverage(case, selection, 0)
    verify_new_case(case, material, counter)

    expired_id, _ = expired
    expired_claims = decisions(request, case.admin, expired_id, review_row(request, case.reader, expired_id, sheet, 2),
                               DECLARATION)
    expired_link = associate(case, product_path, expired_claims)
    verify_saved(case, path, material, expired, expired_link, "restricted", "source_expired")
    coverage(case, selection, 0)
    current_link = associate(case, product_path, claims)
    verify_saved(case, path, material, counter, current_link, "restricted", "origin_bom_review_required")
    coverage(case, selection, 0, "origin_bom_review_required")

    before = comparison(case, product_path)
    source_id = claim_fields["declaredOrigin"]["assertionId"]
    early = rely(case, product_path, before, source_id, 0, status=409)
    case.assertEqual(early["code"], "product_reliance_unavailable")
    bom_origin = base_fields["declaredOrigin"]["assertionId"]
    review(case, bom, bom_origin, 0, "accept")
    coverage(case, selection, 0, "origin_conflict")
    verify_saved(case, path, material, counter, current_link, "restricted", "origin_conflict")
    stale = rely(case, product_path, before, source_id, 0, status=409)
    case.assertEqual(stale["code"], "product_version_conflict")
    after = comparison(case, product_path)
    case.assertEqual(after["history"], [])
    first = rely(case, product_path, after, source_id, 0)
    case.assertEqual((first["version"], first["comparedBaseline"]["assertionId"],
                      first["comparedBaseline"]["version"]), (1, bom_origin, 1))
    coverage(case, selection, 100)
    verify_saved(case, path, material, counter, current_link, "usable", "applicability_current_tracker_proof")
    verify_saved(case, path, material, expired, expired_link, "restricted", "source_expired")

    review(case, bom, bom_origin, 1, "correct", "CN")
    coverage(case, selection, 0, "origin_conflict")
    review(case, bom, bom_origin, 2, "reject")
    coverage(case, selection, 0, "origin_bom_review_required")
    review(case, bom, bom_origin, 3, "accept")
    coverage(case, selection, 0, "origin_conflict")
    review(case, certificate, source_id, 1, "reject")
    coverage(case, selection, 0)
    review(case, certificate, source_id, 2, "accept")
    coverage(case, selection, 0)
    verify_saved(case, path, material, counter, current_link, "historical", "applicability_source_version_changed")
    latest = comparison(case, product_path)
    case.assertIsNone(latest["decision"])
    case.assertEqual(latest["history"], [first])


def verify_new_case(case, material, counter):
    """Keep both exact original review paths inspectable without claiming the contradictory pair is linkable."""
    bom, key = material
    cert, source = counter
    query = urlencode(dict(rowKey=key, projectionVersion=1, sourceDocumentId=cert,
                           sourceProjectionVersion=1, sourceRowKey=source))
    view = request(case.reader, f"/api/documents/{bom}/proof-case?{query}")
    case.assertIn("applicability_origin_conflict", view["blockers"])
    case.assertFalse({"link", "renew"}.intersection(view["availableActions"]))
    for side, version, cell in (("target", 0, "K4"), ("source", 1, "E2")):
        claim, = [item for item in view[side]["assertions"] if item["field"] == "declaredOrigin"]
        case.assertEqual(claim["version"], version)
        case.assertIn(cell, [evidence["locator"]["range"] for evidence in claim["assertion"]["evidence"]])


def coverage(case, selection, percent, issue=None):
    """Inspect cents, percentage, proof and an exact separate navigation pointer on the selected tracker."""
    tracker = request(case.reader, selection)
    line, = tracker["lines"]
    case.assertEqual((tracker["currency"], tracker["totalValue"], tracker["evidenceCoveragePercent"]),
                     ("CAD", 25, percent))
    case.assertEqual((tracker["regionalValue"], tracker["nonRegionalValue"], tracker["unknownOriginValue"]),
                     (0, 25 if percent else 0, 0 if percent else 25))
    case.assertEqual(line["originCountry"], "CN" if percent else None)
    if not percent:
        case.assertEqual(line["originProofs"], [])
    if issue is not None:
        case.assertEqual(line["originIssue"], issue)
        pin = line["observation"]
        query = urlencode(dict(rowKey=pin["rowKey"], projectionVersion=pin["projectionVersion"],
                               sourceFingerprint=pin["sourceFingerprint"]))
        evidence = request(case.reader, f'/api/documents/{pin["documentId"]}/observations?{query}')
        observed, = evidence["items"]
        case.assertEqual(observed["rowKey"], pin["rowKey"])
        country, = [field for field in observed["fields"] if field["field"] == "declaredOrigin"]
        case.assertEqual(country["literal"], "Canada")


def verify_saved(case, path, material, reference, link_id, state, reason, reference_cell="E2"):
    """Locate the same independently cited comparison in both directions without creating any proof."""
    for source, other, actual_cell, other_cell in ((material, reference, "K4", reference_cell),
                                                    (reference, material, reference_cell, "K4")):
        view = request(case.reader, path(*source, projectionVersion=1))
        use, = [item for item in view["recordedUses"] if item["linkId"] == link_id]
        case.assertEqual((use["state"], use["target"]["documentId"], use["target"]["rowKey"]), (state, *other))
        case.assertIn(reason, use["reasons"])
        check = use["declaredOriginCheck"]
        case.assertEqual((check["field"], check["equal"]), ("declaredOrigin", False))
        case.assertEqual((check["source"][0]["locator"]["range"], check["target"][0]["locator"]["range"]),
                         (actual_cell, other_cell))


def associate(case, product_path, source):
    """Store an explicit immutable association; replay must not count it twice."""
    payload = dict(operationId=operation(), source=source, reason="Record exact invented independent source, not reliance")
    detail = request(case.admin, product_path + "/links", payload)
    link, = [item for item in detail["links"] if item["operationId"] == payload["operationId"]]
    return link["id"]


def comparison(case, product_path):
    """Read the current declared comparison, including retained obsolete decisions."""
    return next(item for item in request(case.reader, product_path)["comparisons"] if item["field"] == "declaredOrigin")


def review(case, receipt, assertion, version, action, corrected=None):
    """Submit one controlled exact review choice and assert the distinct version."""
    data = dict(operationId=operation(), expectedVersion=version, action=action, reason="Inspect the cited invented cell")
    if corrected is not None:
        data["correctedValue"] = corrected
    response = request(case.admin, f"/api/documents/{receipt}/reviews/{assertion}/decisions", data)
    case.assertEqual(response["version"], version + 1)


def rely(case, product_path, current, claim, version, status=200):
    """Submit separately justified reliance on one reviewed declaration against the exact observed digest."""
    return request(case.admin, product_path + "/reliance",
                   dict(operationId=operation(), field="declaredOrigin", revision=current["revision"],
                        expectedVersion=version, action="rely_on_source", assertionId=claim,
                        reason="Choose the exact current documented source for this specific origin conflict"), status=status)


def operation():
    """Generate an independent operation key for one synthetic command."""
    return str(uuid.uuid4())
