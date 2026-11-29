"""Isolated baseline coverage, explicit authority and withdrawal measurements for the S0 fixture."""
import uuid
from urllib.parse import urlencode

from workspace_client import api_json

IDENTITY = ("productId", "lineId", "partId", "lotId", "supplierId")
DECLARATION = (*IDENTITY, "declaredOrigin", "documentType", "validTo")


def review_row(request, cookie, receipt, sheet, physical_row):
    """Find exact fields on the specified sheet and physical row using all review pages."""
    row, offset = {}, 0
    while offset is not None:
        items = request(cookie, f"/api/documents/{receipt}/reviews?offset={offset}&limit=50")
        for item in items["items"]:
            context = item.get("workbookRow", {})
            if (context.get("sheet"), context.get("row")) == (sheet, physical_row):
                row[item["source"]["field"]] = item
        offset = items["nextOffset"]
    return row


def decisions(request, admin, receipt, row, fields):
    """Approve named cited fields through explicit current-version review for this receipt."""
    assertions = []
    for field in fields:
        item = row[field]
        assert item["source"]["status"] == "candidate" and item["version"] == 0
        assertion = item["assertionId"]
        outcome = request(admin, f"/api/documents/{receipt}/reviews/{assertion}/decisions",
                          dict(operationId=str(uuid.uuid4()), expectedVersion=0, action="accept",
                               reason="Independently inspected the invented native row"))
        assert outcome["version"] == 1
        assertions.append({"assertionId": assertion, "version": 1})
    return {"documentId": receipt, "assertions": assertions}


def value(request, reader, receipt, product, revision):
    """Read selected tracker coverage for one exact receipt and product revision."""
    path = "/api/product-lines/tracker?" + urlencode(dict(productKey=product, revision=revision, bomReceiptId=receipt))
    view = request(reader, path)
    fields = {key: view[key] for key in ("totalValue", "knownValue", "regionalValue", "nonRegionalValue",
                                        "unknownOriginValue", "evidenceCoveragePercent", "regionalEvidencePercent",
                                        "currency")}
    fields["documentedOriginValue"] = view["regionalValue"] + view["nonRegionalValue"]
    return fields


def coverage_probe(request, base, admin, reader, docs):
    """Record synthetic coverage before review, after review, explicit link and withdrawal."""
    bom, certificate = docs["invented-multi-bom.xlsx"], docs["invented-scoped-declaration.xlsx"]
    main, other = "SYNTH-ROTOR-01", "SYNTH-ROTOR-02"
    snapshots = {"beforeReview": value(request, reader, bom, main, "R1")}
    component = review_row(request, reader, bom, main, 4)
    source = review_row(request, reader, certificate, "Synthetic declaration", 2)
    if not set(IDENTITY) <= component.keys() or not set(DECLARATION) <= source.keys():
        return snapshots | {"completed": False, "missingComponentFields": sorted(set(IDENTITY) - component.keys()),
                            "missingDeclarationFields": sorted(set(DECLARATION) - source.keys())}
    reference = decisions(request, admin, bom, component, IDENTITY)
    reviewed = decisions(request, admin, certificate, source, DECLARATION)
    snapshots["afterReview"] = value(request, reader, bom, main, "R1")
    line_data = dict(operationId=str(uuid.uuid4()), reason="Exact BOM row in synthetic reference", source=reference)
    assert api_json(base, "/api/product-lines", line_data, reader)[0] == 403
    line = request(admin, "/api/product-lines", line_data)
    assert (line["basis"], line["location"]["row"], line["location"]["sheet"]) == ("workbook", 4, main)
    uri = f'/api/product-lines/{line["id"]}/links'
    link = dict(operationId=str(uuid.uuid4()), reason="Matching product, line and part reviewed explicitly",
                source=reviewed)
    assert api_json(base, uri, link, reader)[0] == 403
    request(admin, uri, link)
    snapshots["afterLink"] = value(request, reader, bom, main, "R1")
    duplicate = request(admin, uri, link)
    origin, = [claim for claim in duplicate["comparisons"] if claim["field"] == "declaredOrigin"]
    assert len(origin["sources"]) == 1, "Intentional replay must not duplicate a proof source."
    snapshots["otherScopeAfterLink"] = value(request, reader, bom, other, "R2")
    claim = source["declaredOrigin"]["assertionId"]
    claim_path = f"/api/documents/{certificate}/reviews/{claim}/decisions"
    stale = dict(operationId=str(uuid.uuid4()), expectedVersion=0, action="reject", reason="Stale synthetic action")
    assert api_json(base, claim_path, stale, admin)[0] == 409
    request(admin, claim_path, dict(operationId=str(uuid.uuid4()), expectedVersion=1, action="reject",
                                    reason="Withdrew synthetic origin claim after coverage check"))
    snapshots["afterWithdrawal"] = value(request, reader, bom, main, "R1")
    return snapshots | {"completed": True, "explicitReviews": len(IDENTITY) + len(DECLARATION),
                        "explicitLinkDecisions": 1, "manualReferenceCreations": 1, "linkReplayUnique": True,
                        "readerReferenceAndLinkDenied": True, "staleDecisionDenied": True}
