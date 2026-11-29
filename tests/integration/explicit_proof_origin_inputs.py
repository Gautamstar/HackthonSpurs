"""Independent dual-column declaration and current-versus-historical scoped origin assertions."""
from uuid import uuid4

from explicit_scoped_proof_cases import case_path, check_coverage, check_uses, request
from origin_vault_fixtures import DECLARATION, XLSX, book
from scoped_product_floor_fixture import FUTURE_REVISION, FUTURE_SHEET, R1, future_sources


def origins_fixture():
    """Create the future receipt plus two separately printed agreeing origin cells, leaving L2 unreviewed initially."""
    bom, (_, _, _) = future_sources()
    declaration = book(((FUTURE_SHEET, (
        (*DECLARATION, "Manufacturing Origin"),
        (R1, FUTURE_REVISION, 10, "SYN-FLANGE", "China", "Supplier Declaration",
         "2026-01-01", "2099-12-31", "Fictive Metals", "SYN-MET-1", "L-N", "China"),
    )),))
    return bom, ("independent-certificate.xlsx", XLSX, declaration)


def change_other(admin, reader, future, cert, previous):
    """Correct the non-pinned L2 then later accept its original literal through separate versioned review."""
    case = request(reader, case_path(future, cert))
    claim, = [item for item in case["source"]["assertions"] if item["field"] == "manufacturingOrigin"]
    assert claim["version"] == previous and claim["assertion"]["evidence"][0]["locator"]["range"] == "L2", claim
    fields = {"action": "correct", "correctedValue": "MX"} if previous == 0 else {"action": "accept"}
    path = f'/api/documents/{cert[0]}/reviews/{claim["assertionId"]}/decisions'
    result = request(admin, path, dict(operationId=str(uuid4()), expectedVersion=previous,
                                       reason="Independent review of separate L2 documentary claim", **fields))
    assert result["version"] == previous + 1


def assert_conflicted(reader, old, future, cert, line, predecessors):
    """Require no current sole claim despite both cited current countries, and unchanged old history on either binary."""
    root, first, child = predecessors
    check_coverage(reader, old, future, 68.98, 0)
    check_uses(reader, future, cert, {root: "historical", first: "historical", child: "restricted"})
    detail = request(reader, f"/api/product-lines/{line}")
    fields = {item["field"]: item for item in detail["comparisons"]}
    declared, manufactured = fields["declaredOrigin"], fields["manufacturingOrigin"]
    assert declared["decision"] is None and len(declared["history"]) == 1
    assert {item["value"] for item in declared["sources"]} == {"CN"}
    assert {item["value"] for item in manufactured["sources"]} == {"MX"}
    assert not any(item["eligible"] for item in detail["trackerOriginAuthorizations"])
