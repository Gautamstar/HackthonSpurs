"""Independent S2 source answers and real isolated API setup, frozen on 993f9ef."""
from datetime import date, datetime, timezone
import secrets
from urllib.parse import urlencode
from uuid import UUID, uuid4

from observation_test_environment import configure, stack, terminal_run, wait_for
from origin_vault_baseline import admit
from origin_vault_coverage_probe import DECLARATION, IDENTITY, decisions, review_row
from origin_vault_fixtures import DECLARATION as DECLARATION_HEADERS, XLSX, book, originals
from workspace_client import api_json, session

DIRECTORY = "/api/workspace/evidence"
COLLECTIONS = ("documents", "results", "products", "materials", "suppliers", "certificates", "exceptions")
BOM = "invented-multi-bom.xlsx"
DECLARATION_BOOK = "invented-scoped-declaration.xlsx"
PARTIAL = "invented-ambiguous.xlsx"
SCAN = "invented-ambiguous-scan.pdf"
R1 = "SYNTH-ROTOR-01"
R2 = "SYNTH-ROTOR-02"
# Physical rows and only those rows, in ordinal sheet order, before seeing S2 responses.
MATERIALS = {R1: {4: "SYN-FLANGE", 5: "SYN-PIN", 6: "SYN-RING", 7: "SYN-BOLT",
                  8: "SYN-WASHER", 9: "SYN-NUT", 10: "SYN-SPACER"}, R2: {4: "SYN-FLANGE"}}
CERTIFICATE_SHEET = "Synthetic declaration"
EXPIRED_END = date.fromisoformat("2020-12-31")
BOUNDARIES = "Independent scopes"


def directory(name, **query):
    """Build a directory path with explicit percent-encoded filters for a named collection."""
    return endpoint(f"{DIRECTORY}/{name}", **query)


def endpoint(path, **query):
    """Set wire query keys without composing strings from untrusted fields."""
    return path + ("?" + urlencode(query) if query else "")


def observation(doc, **query):
    """Address one admitted document's business projection by its opaque receipt."""
    return endpoint(f"/api/documents/{doc}/observations", **query)


def applicability(doc, row_key):
    """Address applicability for exactly one document-row identity."""
    return endpoint(f"/api/documents/{doc}/applicability", rowKey=row_key)


def request(cookie, path, data=None, status=200, method=None):
    """Call the isolated API and demand its public status and non-cacheable private success."""
    code, headers, payload = api_json(stack.DocumentsAPI.base, path, data, cookie, method, marked=data is not None)
    assert code == status, (path, code, status, (payload or {}).get("code"))
    if code == 200:
        assert headers.get("Cache-Control") == "no-store", path
    return payload


def reader_account(admin):
    """Create a fresh credential and authenticated reader for only this disposable workspace."""
    username, pw = "qa-" + uuid4().hex[:12], secrets.token_urlsafe(30)
    user = request(admin, "/api/users", dict(username=username, password=pw, displayName="Synthetic QA reader",
                                            role="reader"), status=201)
    return user, session(stack.DocumentsAPI.base, username, pw)


def start_workspace(cleanup):
    """Start disposable Release API, DB, tabular and local PDF workers, with no outside service input."""
    configure()
    stack.ENV["UPLOAD_MAX_BYTES"] = "262144"
    cleanup(stack.compose, "--profile", "local-pdf", "down", "-v", "--remove-orphans", "--rmi", "local")
    stack.compose("--profile", "local-pdf", "up", "--build", "-d", "--wait", "--wait-timeout", "180",
                  "api", "workbook-worker", "pdf-worker")
    stack.DocumentsAPI.ready()
    admin = stack.DocumentsAPI.cookie
    _, reader = reader_account(admin)
    docs = {name: str(UUID(admit(name, media, data, reader))) for name, (media, data) in originals().items()}
    wait_for(lambda: all(terminal_run(doc) for doc in docs.values()))
    return admin, reader, docs


def read_pages(cookie, path, **filters):
    """Walk bounded pages at a fixed filter and verify no cycle, duplicates or page size drift."""
    cursor, seen_cursors, all_items = None, set(), []
    for _ in range(100):
        query = filters if cursor is None else filters | {"cursor": cursor}
        page = request(cookie, endpoint(path, **query))
        assert {"items", "nextCursor"} <= page.keys()
        assert len(page["items"]) <= filters.get("limit", 25)
        all_items.extend(page["items"])
        cursor = page["nextCursor"]
        if cursor is None:
            return all_items
        assert page["items"] and cursor not in seen_cursors, "Empty intermediate page or cursor cycle."
        seen_cursors.add(cursor)
    raise AssertionError("Did not reach the end of a bounded synthetic collection.")


def exact_row(cookie, doc, sheet, row_number):
    """Find the opaque observation identity by exact source sheet and physical row."""
    rows = read_pages(cookie, observation(doc), limit=2)
    hit, = [item for item in rows if (item["locator"].get("sheet"), item["locator"].get("row")) == (sheet, row_number)]
    return hit


def field(item, name):
    """Extract a named typed assertion while rejecting ambiguous duplicates."""
    found, = [entry for entry in item["fields"] if entry["field"] == name]
    return found


def cited(field_value, sheet, cell, literal):
    """Compare the exact coordinate and quoted literal of an independently annotated native cell."""
    return any(e["locator"].get("sheet") == sheet and e["locator"].get("range") == cell and
               e["excerpt"] == literal for e in field_value["evidence"])


def authority_counts():
    """Use read-only checks on disposable ledgers to detect unrequested authority writes."""
    return stack.sql("""SELECT concat_ws('/',
        (SELECT count(*) FROM candidate_review_decisions),
        (SELECT count(*) FROM private_product_lines),
        (SELECT count(*) FROM private_product_links),
        (SELECT count(*) FROM private_product_reliance));""")


def explicit_confirmed_link(admin, reader, docs, approve_phase):
    """Create source-version approvals then one explicit link only on the scoped S0 target."""
    bom, declared = docs[BOM], docs[DECLARATION_BOOK]
    bom_row = review_row(request, reader, bom, R1, 4)
    declaration = review_row(request, reader, declared, CERTIFICATE_SHEET, 2)
    reference = decisions(request, admin, bom, bom_row, IDENTITY)
    approved = decisions(request, admin, declared, declaration, DECLARATION)
    approve_phase()
    specification = dict(operationId=str(uuid4()), reason="Verified exact synthetic BOM coordinate", source=reference)
    request(reader, "/api/product-lines", specification, status=403)
    line = request(admin, "/api/product-lines", specification)
    assert (line["location"]["sheet"], line["location"]["row"]) == (R1, 4)
    link_path = f'/api/product-lines/{line["id"]}/links'
    link_data = dict(operationId=str(uuid4()), reason="Explicit use of synthetic matching declaration", source=approved)
    request(reader, link_path, link_data, status=403)
    linked = request(admin, link_path, link_data)
    link, = linked["links"]
    return line["id"], link["id"], approved["assertions"]


def expected_as_of(view):
    """Use a UTC calendar bound, not a candidate-controlled time or an implicit expiry policy."""
    as_of = date.fromisoformat(view["asOf"])
    assert EXPIRED_END < as_of <= datetime.now(timezone.utc).date()
    return as_of


def import_many_materials(reader):
    """Import more than twenty exact candidate source coordinates without proposed links or review."""
    header = "Product,Revision,Line,Part,Lot,Supplier ID,Qty,Unit,Description\r\n"
    body = "".join(f"{R1},R1,10,SYN-FLANGE,L-A,SYN-MET-1,1,EA,Independent observation {i}\r\n"
                   for i in range(1, 23))
    doc = str(UUID(admit("scope-limit.csv", "text/csv", (header + body).encode(), reader)))
    wait_for(lambda: terminal_run(doc))
    return doc


def import_near_matches(reader):
    """Import exact product-line-part distractors with one known mismatch and a name-only lookalike."""
    doc = book(((BOUNDARIES, (
        DECLARATION_HEADERS,
        (R1, "R9", 10, "SYN-FLANGE", "Mexico", "Supplier Declaration", "2026-01-01", "2099-12-31", "Fictive Metals", "SYN-MET-1", "L-A"),
        (R1, "R1", 10, "SYN-FLANGE", "China", "Supplier Declaration", "2026-01-01", "2099-12-31", "Fictive Metals", "SYN-MET-1", "L-Q"),
        (R1, "R1", 10, "SYN-FLANGE", "Mexico", "Supplier Declaration", "2026-01-01", "2099-12-31", "Fictive Metals", "SYN-MET-2", "L-A"),
        (R1, "R1", 10, "SYN-FLANGE", "Mexico", "Supplier Declaration", "2026-01-01", None, "Fictive Metals", "SYN-MET-1", "L-A"),
        (None, None, None, "SYN-FLANGE", "Mexico", "Supplier Declaration", "2026-01-01", "2099-12-31", "Fictive Metals", None, None),
    )),))
    receipt = str(UUID(admit("independent-near-matches.xlsx", XLSX, doc, reader)))
    wait_for(lambda: terminal_run(receipt))
    return receipt


def unread_examples(reader):
    """Exercise real local over-budget failure and hold one snapshot queued without direct SQL writes."""
    failed = str(UUID(admit("over-limit.csv", "text/csv", b"," * 5000, reader)))

    def failed_read():
        """Wait for the native lane to publish its actual supported-file budget failure."""
        state = request(reader, f"/api/documents/{failed}")
        return state if state["state"] == "Failed" else None

    state = wait_for(failed_read)
    assert (state["failureCode"], state["attempt"]) == ("csv_over_budget", 1)
    stack.compose("stop", "workbook-worker")
    queued = str(UUID(admit("not-read-yet.csv", "text/csv", b"Part,Qty,Unit\r\nSYN-ON-HOLD,2,EA\r\n", reader)))
    assert request(reader, f"/api/documents/{queued}")["state"] == "Queued"
    return failed, queued


def resume_tabular_worker():
    """Restore only the worker that the test paused in its disposable Compose project."""
    stack.compose("start", "workbook-worker")
