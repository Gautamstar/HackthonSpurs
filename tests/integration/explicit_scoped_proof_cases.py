"""Build exact operator intents and verify bidirectional effect independently of the V2 case response."""
from pathlib import Path
import secrets
from uuid import UUID, uuid4

from observation_test_environment import terminal_run, wait_for
from origin_vault_baseline import admit
from origin_vault_coverage_probe import decisions, review_row, value
from origin_vault_directory_cases import (
    BOM, CERTIFICATE_SHEET, DECLARATION_BOOK, R1, applicability, endpoint, exact_row, originals,
    reader_account, request, stack,
)
from scoped_product_floor_fixture import FUTURE_REVISION, FUTURE_SHEET, future_sources
from workspace_client import session


def import_inputs(admin, future=future_sources):
    """Admit four fixed invented originals, waiting for real native projection and remembering exact source coordinates."""
    _, reader = reader_account(admin)
    inputs = [(name, media, data) for name, (media, data) in originals().items() if name in (BOM, DECLARATION_BOOK)]
    inputs.extend(future())
    inputs = [(str(UUID(admit(name, media, data, reader))), name) for name, media, data in inputs]
    wait_for(lambda: all(terminal_run(receipt) for receipt, _ in inputs))
    documents = {name: receipt for receipt, name in inputs}
    old, old_cert = documents[BOM], documents[DECLARATION_BOOK]
    future, cert = documents["independent-revision.xlsx"], documents["independent-certificate.xlsx"]
    return reader, documents, (operand(reader, old, R1, 4), operand(reader, old_cert, CERTIFICATE_SHEET, 2),
                               operand(reader, future, R1, 4), operand(reader, cert, FUTURE_SHEET, 2))


def operand(reader, receipt, sheet, row):
    """Return the physically located immutable receipt, generation, and opaque observed row key."""
    projected = exact_row(reader, receipt, sheet, row)
    version = request(reader, f"/api/documents/{receipt}/observations")["projectionVersion"]
    return receipt, version, projected["rowKey"]


def case_path(target, source=None):
    """Use the agreed locator query, never a caller-selected loose line UUID."""
    receipt, version, row = target
    query = dict(projectionVersion=version, rowKey=row)
    if source is not None:
        src, ver, key = source
        query |= dict(sourceDocumentId=src, sourceProjectionVersion=ver, sourceRowKey=key)
    return endpoint(f"/api/documents/{receipt}/proof-case", **query)


def draft(reader, target, action, source=None, **fields):
    """Read a fresh case digest and bind one explicit intent without an implicit review or confirmation."""
    path = case_path(target, source)
    case = request(reader, path)
    payload = dict(caseId=case["caseId"], expectedDigest=case["expectedDigest"], operationId=str(uuid4()),
                   action=action, reason=f"Independently confirm synthetic scoped {action}", **fields)
    return path, case, payload


def approved(admin, reader, target, sheet, physical_row, fields):
    """Append only the explicitly selected exact current assertions through the established review contract."""
    document, _, _ = target
    seen = review_row(request, reader, document, sheet, physical_row)
    return decisions(request, admin, document, seen, fields)["assertions"]


def other_admin(admin):
    """Create one isolated second administrator to test actor-bound scoped operation IDs."""
    username, secret = "scope-" + uuid4().hex[:12], secrets.token_urlsafe(24)
    request(admin, "/api/users", dict(username=username, password=secret, displayName="Other synthetic admin", role="admin"),
            status=201)
    return session(stack.DocumentsAPI.base, username, secret)


def check_coverage(reader, old, future, old_pct, future_pct):
    """Require the correct denominator and exact revision-specific covered share, with no doubled weights."""
    for operand, revision, total, percent in ((old, "R1", 1000, old_pct), (future, FUTURE_REVISION, 120, future_pct)):
        data = value(request, reader, operand[0], R1, revision)
        assert (data["totalValue"], data["evidenceCoveragePercent"]) == (total, percent), (revision, data)
    wrong = request(reader, endpoint("/api/product-lines/tracker", productKey=R1, revision="R1", bomReceiptId=future[0]))
    assert wrong["totalValue"] is None and wrong["evidenceCoveragePercent"] is None, wrong


def check_uses(reader, target, source, states):
    """Require the same explicit genealogy endpoints to prove one current use and exact immutable historical records."""
    for left, right in ((target, source), (source, target)):
        uses = request(reader, applicability(left[0], left[2]))["recordedUses"]
        assert {use["linkId"]: use["state"] for use in uses} == states, uses
        assert len(uses) == len(states), uses
        for use in uses:
            assert use["target"]["rowKey"] == right[2] and use["target"]["documentId"] == right[0]


def read_original(selector):
    """Hash the exact mounted clone object by its deterministic receipt storage name."""
    raw = stack.compose("exec", "-T", "api", "sha256sum",
                        "/data/originals/" + selector[0].replace("-", "") + ".original", capture=True)
    return raw.split()[0]
