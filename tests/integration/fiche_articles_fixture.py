"""Serve only local synthetic document uploads, projections and directory pages."""
from urllib.parse import parse_qs, urlsplit

from proof_case_browser_stub import BASE, CREATED, MATERIAL, CaseBrowserStub

DOC = MATERIAL
RESULTS = "/api/workspace/evidence/results"
OBS = f"/api/documents/{DOC}/observations"
CURSOR = "a" * 87


def item(i):
    """Return a result with independently known identity, original cells and amounts."""
    row = i + 3
    locator = dict(kind="cells", sheet="Invented workbook", range=f"A{row}", row=row)
    fields = []
    code = "Z-TAIL-26" if i == 25 else f"A-ITEM-{i:02d}"
    values = [("partId", code, None), ("productId", "A different product" if i == 0 else "Invented workbook", None),
              ("description", "Fixture spacer", None), ("supplier", "Invented metal works", None),
              ("quantity", "12", "kg"), ("unitCost", "0", "CAD"), ("extendedCost", "19.5", None),
              ("declaredOrigin", "CA", None)]
    if i == 25:
        values.append(("lotId", "LOT-2026-029", None))
    for col, (name, value, unit) in zip("ABCDEFGHI", values):
        field_location = locator | dict(range=f"{col}{row}")
        fields.append(dict(field=name, literal=value, normalized=value, unit=unit, status="candidate",
                           evidence=[dict(locator=field_location, excerpt=value, cellSource="literal")]))
    return dict(id=f"{i+1:064x}", documentId=DOC, projectionVersion=1, rowKey=f"Fixture/{row}/1",
                scopeKey="Invented workbook", kind="material", label=code, locator=locator, readingState="Completed",
                status="partial", mediaType="text/csv", createdAt=CREATED,
                scopeCount=None, issues=["missing_fields"], fields=fields)


class FicheArticleFixture(CaseBrowserStub):
    """Record exact read bounds and inject only a synthetic receipt lifecycle."""

    def __init__(self, role, *, pending=False, changed=False):
        """Set up a 26-row publication where the last item is not initially displayed."""
        super().__init__(role)
        self.pending, self.changed = pending, changed
        self.observation_reads = 0
        self.requests = []

    def respond(self, route):
        """Return local assets, exact receipt responses and globally filtered directory pages."""
        req = route.request
        url = urlsplit(req.url)
        if url.netloc != urlsplit(BASE).netloc or not url.path.startswith("/api/"):
            return super().respond(route)
        q = parse_qs(url.query)
        self.requests.append((req.method, url.path, q))
        if url.path == "/api/documents" and req.method == "POST":
            assert req.header_value("x-ocr-provider") is None
            return route.fulfill(status=202, json=dict(id=DOC))
        if url.path == OBS:
            self.observation_reads += 1
            waiting = self.pending and self.observation_reads == 1
            key = q.get("rowKey", [None])[0]
            exact = next((item(i) for i in range(26) if item(i)["rowKey"] == key), None)
            rows = [] if waiting else [exact] if exact else [item(i) for i in range(10)]
            return route.fulfill(json=dict(documentId=DOC, readingState="Completed",
                status="awaiting_projection" if waiting else "partial", failureCode=None, mediaType="text/csv",
                sendToOcr=False, originalDownloadAllowed=False, createdAt=CREATED,
                projectionVersion=1, sourceFingerprint="2"*64, readerVersion="synthetic",
                issues=[], observedRows=0 if waiting else 26, rowCount=0 if waiting else 26,
                fieldCount=0 if waiting else 209, items=rows, nextCursor=None))
        if url.path == RESULTS:
            assert q.get("documentId") == [DOC], f"Missing receipt scope: {q}"
            search = q.get("q", [""])[0].lower()
            filtered = [item(i) for i in range(26) if search in item(i)["label"].lower()]
            if q.get("status") not in (None, ["partial"]) or q.get("kind") not in (None, ["material"]):
                filtered = []
            if q.get("sort") == ["name-desc"]:
                filtered.reverse()
            anchor = 25 if q.get("cursor") == [CURSOR] else 0
            assert not anchor or len(filtered) > 25, f"Reused a cursor after query change: {q}"
            page = filtered[anchor:anchor+25]
            if self.changed and page:
                page[0]["projectionVersion"] = 2
            return route.fulfill(json=dict(items=page, nextCursor=CURSOR if len(filtered) > anchor + 25 else None))
        if url.path == "/api/workspace/evidence/documents":
            return route.fulfill(json=dict(items=[dict(documentId=DOC, label="Invented parts workbook", kind="bill_of_materials")]
                                           if q.get("documentId") else [], nextCursor=None))
        if url.path.endswith("/applicability"):
            key = q["rowKey"][0]
            return route.fulfill(json=dict(source=dict(documentId=DOC, rowKey=key, projectionVersion=1, trackerScope=None),
                                           recordedUses=[], suggestions=[], lookupState="insufficient_identity", truncated=False))
        return super().respond(route)

class InvoiceArticleFixture(FicheArticleFixture):
    """Model one backend-published invoice material appended after raw transcript rows."""

    def __init__(self, mismatch=None, *, outcome="partial", ocr_notes=False):
        """Select a conflicting invoice number, stale version, or non-exhaustive material page."""
        super().__init__("reader")
        self.mismatch = mismatch
        self.outcome = outcome
        self.issues = ["ocr_record_boundaries_unverified", "unattributed_text"] if ocr_notes else []
        if ocr_notes and outcome == "partial":
            self.issues.append("missing_fields")

    def invoice_rows(self):
        """Return the actual row and per-field page citations, independent of the display title."""
        number = "INV-FX-029"
        locator = dict(kind="page", page=1, fragment=1, line=8)
        typed = item(25) | dict(kind="material", rowKey="page/1/1/8//invoice-item", label="PART-294",
                               locator=locator, mediaType="image/png", scopeKey=None, status=self.outcome, fields=[],
                               issues=[] if self.outcome == "available" else ["missing_fields"])
        for key, text, norm, line in [("documentType", "Factura de materiales", "supplier_invoice", 1),
                                      ("invoiceNumber", number, number, 3), ("partId", "PART-294", "PART-294", 8),
                                      ("unitCost", "CAD 25.00", "25.00", 12)]:
            typed["fields"].append(dict(field=key, literal=text, normalized=norm, status="candidate",
                                        unit="CAD" if key == "unitCost" else None,
                                        evidence=[dict(locator=locator | dict(line=line), excerpt=text, cellSource=None)]))
        raw = [typed | dict(id=f"{i+1:064x}", rowKey=f"page/1/1/{i+1}", label=f"RAW {i+1}",
                            kind="unmapped_reading", locator=locator | dict(line=i+1), fields=[]) for i in range(18)]
        return raw, typed

    def respond(self, route):
        """Answer the bounded materials query independently of ordinary article search and sort."""
        url = urlsplit(route.request.url)
        query = parse_qs(url.query)
        if url.path not in (OBS, RESULTS, "/api/workspace/evidence/materials", "/api/workspace/evidence/documents"):
            return super().respond(route)
        self.requests.append((route.request.method, url.path, query))
        raw, typed = self.invoice_rows()
        if url.path == OBS:
            return route.fulfill(json=dict(documentId=DOC, readingState="Completed", status=self.outcome,
                failureCode=None, mediaType="image/png", sendToOcr=True, originalDownloadAllowed=False,
                createdAt=CREATED, projectionVersion=1, sourceFingerprint="2"*64, readerVersion="synthetic",
                issues=self.issues, observedRows=19, rowCount=19, fieldCount=4, items=raw[:10], nextCursor="x"*32))
        if url.path == "/api/workspace/evidence/materials":
            assert query == dict(documentId=[DOC], sort=["newest"], limit=["2"]), query
            if self.mismatch == "duplicate":
                typed["fields"].append(typed["fields"][1] | dict(literal="INV-FX-030", normalized="INV-FX-030"))
            if self.mismatch == "stale":
                typed["projectionVersion"] = 2
            return route.fulfill(json=dict(items=[typed], nextCursor=CURSOR if self.mismatch == "cursor" else None))
        if url.path == RESULTS:
            return route.fulfill(json=dict(items=raw+[typed], nextCursor=None))
        document = dict(id=DOC, documentId=DOC, kind="document", label=None, rowKey=None, projectionVersion=1,
                        status=self.outcome, readingState="Completed", mediaType="image/png", createdAt=CREATED,
                        scopeCount=0, issues=self.issues, fields=[], locator=None)
        return route.fulfill(json=dict(items=[document], nextCursor=None))
