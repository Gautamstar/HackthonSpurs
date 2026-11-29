"""Serve strictly synthetic proof-case contract responses to a production bundle browser."""
import mimetypes
from pathlib import Path
from urllib.parse import parse_qs, urlencode, urlsplit

DIST = Path(__file__).resolve().parents[2] / "frontend" / "dist"
BASE = "http://127.0.0.1:19165"
MATERIAL = "10000000-0000-4000-8000-000000000011"
FIRST = "10000000-0000-4000-8000-000000000022"
SECOND = "10000000-0000-4000-8000-000000000033"
ACTOR = "10000000-0000-4000-8000-000000000044"
LINE = "10000000-0000-4000-8000-000000000055"
LINKS = {FIRST: "10000000-0000-4000-8000-000000000066", SECOND: "10000000-0000-4000-8000-000000000077"}
KEYS = {MATERIAL: "BOM/4/1", FIRST: "Declaration/5/1", SECOND: "Declaration/6/1"}
CLAIMS = {"productId": "SYN-FRAME", "lineId": "10", "partId": "SYN-SPACER",
          "lotId": "LOT-1", "supplierId": "SUP-1", "declaredOrigin": "MX"}
LOC = dict(kind="cells", sheet="Fixture", range="A4")
CREATED = "2026-11-29T16:00:00Z"


def fiche(document, **options):
    """Return the exact supported synthetic fiche address with optional case selectors."""
    return f"{BASE}/#/documents/{document}/fiche?" + urlencode(dict(rowKey=KEYS[document], projectionVersion=1, **options))


def reference(document):
    """Return one exact material or declaration row in its independently known receipt."""
    return dict(documentId=document, projectionVersion=1, rowKey=KEYS[document], sourceFingerprint="3" * 64,
                kind="material" if document == MATERIAL else "declaration",
                label="Invented spacer" if document == MATERIAL else "Invented declaration",
                locator=LOC, trackerScope=None)


def operand(document, version=1):
    """Distinguish the immutable printed value from the current accepted or corrected claim."""
    claims = []
    seed = 20 if document == MATERIAL else 40 if document == FIRST else 60
    for index, (field, value) in enumerate(CLAIMS.items()):
        if document == MATERIAL and field == "declaredOrigin":
            continue
        literal = "Mexico" if field == "declaredOrigin" else value
        source = dict(field=field, rawValue=literal, normalizedValue=value, unit=None, status="candidate",
                      evidence=[dict(locator=LOC, excerpt=literal, cellSource="literal")])
        claims.append(dict(assertionId=f"{seed + index:064x}", version=version, field=field,
                           reviewAction="correct" if literal != value else "accept",
                           assertion=source, reviewedValue=value, reviewedUnit=None, locationKind="row"))
    row = reference(document)
    return {key: value for key, value in row.items() if key not in {"label", "trackerScope"}} | dict(
        productKey="SYN-FRAME", revision="R1", lineKey="10", partId="SYN-SPACER",
        supplierId="SUP-1", lotId="LOT-1", assertions=claims)


def assertion_refs(document):
    """Record real-shaped current link operands for the fixture's exact receipt."""
    return [dict(assertionId=c["assertionId"], version=c["version"]) for c in operand(document)["assertions"]]


def proof(include_second, identical_details):
    """Return equal compared values from different already-recorded, eligible document pins."""
    candidates = []
    links = []
    for document, link in LINKS.items():
        if document == SECOND and not include_second:
            continue
        claim = operand(document)["assertions"][-1]
        candidates.append(dict(linkId=link, documentId=document, assertionId=claim["assertionId"],
                               version=claim["version"], value=claim["reviewedValue"], unit=None, source=claim["assertion"],
                               eligibleForReliance=True, restriction=None, actorId=ACTOR, decidedAt=CREATED))
        early = document == FIRST or identical_details
        links.append(dict(id=link, source=dict(documentId=document, assertions=assertion_refs(document)), active=True,
                          documentType="supplier_declaration", documentDate="2026-06-01" if early else "2026-09-01",
                          validTo="2027-01-01", reason="June statement checked" if early else "September statement checked"))
    comparison = dict(field="declaredOrigin", status="match", revision="9" * 64, baseline=None,
                      baselineEligibleForReliance=False, baselineRestriction=None, sources=candidates,
                      decision=None, history=[])
    authorized = [{key: item[key] for key in ("linkId", "assertionId", "version")} |
                  {"eligible": True} for item in candidates]
    return dict(baselineActive=True, links=links, comparisons=[comparison], trackerOriginAuthorizations=authorized)


class CaseBrowserStub:
    """Implement only allowlisted local routes and record every case operation and comparison."""

    def __init__(self, role):
        """Initialize synthetic scenario, exact CAS counter and lost acknowledgement controls."""
        self.role = role
        self.gets = []
        self.posts = []
        self.review_posts = []
        self.journal = {}
        self.generation = 1
        self.review_version = 1
        self.review_head = None
        self.lose_next_ack = False
        self.wrong_source = False
        self.identical_details = False
        self.case_id = "5" * 64

    @property
    def digest(self):
        """Return the current synthetic digest for the fixture case."""
        return f"{self.generation:064x}"

    def case(self, source):
        """Emit the current material, optional declaration and activity from this case only."""
        return dict(caseId=self.case_id, expectedDigest=self.digest, writesEnabled=True,
                    target=operand(MATERIAL, self.review_version), source=operand(source) if source else None,
                    baseline=dict(kind="scoped", lineId=LINE), renewableLinkId=None, blockers=[],
                    availableActions=["link", "rely"] if source and not self.journal else ["rely"],
                    events=[], eventsTruncated=False,
                    proof=proof(source != SECOND or bool(self.journal), self.identical_details))

    def applicability(self, document):
        """Expose a recorded counterpart and distinct suggestion in either direction."""
        first, suggestion = (FIRST, SECOND) if document == MATERIAL else (MATERIAL, MATERIAL)
        use = dict(linkId=LINKS[FIRST], lineId=LINE, target=reference(first), trackerScope=None, state="usable",
                   reasons=[], recordedAt=CREATED, evidenceDocumentId=FIRST, sourceAssertions=[],
                   targetIdentity=dict(productId="SYN-FRAME", lineId="10", partId="SYN-SPACER"))
        return dict(source=reference(document), asOf="2026-11-29", lookupState="searched", truncated=False,
                    recordedUses=[] if document == SECOND else [use],
                    suggestions=[] if document == FIRST else [dict(target=reference(suggestion), state="candidate", checks=[], reasons=[])])

    def respond(self, route):
        """Serve local production files or the exact synthetic API operation requested by the page."""
        url = urlsplit(route.request.url)
        if url.netloc != urlsplit(BASE).netloc:
            return route.abort()
        if not url.path.startswith("/api/"):
            file = (DIST / (url.path.lstrip("/") or "index.html")).resolve()
            if file.is_relative_to(DIST.resolve()) and file.is_file():
                return route.fulfill(body=file.read_bytes(), content_type=mimetypes.guess_type(file)[0] or "text/plain")
            return route.fulfill(status=404)
        if url.path == "/api/auth/me":
            return route.fulfill(json=dict(id=ACTOR, username="invented", displayName="Synthetic operator",
                                           role=self.role, active=True))
        if url.path == "/api/workspace/continuation" and route.request.method == "GET":
            return route.fulfill(json=dict(state="empty" if self.role == "admin" else "read_only", version=0, target=None))
        parts = url.path.split("/")
        if len(parts) < 5 or parts[2] != "documents":
            return route.fulfill(status=404, json=dict(code="unexpected_fixture_request"))
        document, resource = parts[3:5]
        method = route.request.method
        if resource == "observations" and document in KEYS and method == "GET":
            row = reference(document) | dict(issues=[], fields=[], scopeKey="fixture")
            return route.fulfill(json=dict(documentId=document, projectionVersion=1, status="available",
                                           readingState="Completed", createdAt=CREATED, items=[row], nextCursor=None))
        if resource == "applicability" and document in KEYS and method == "GET":
            return route.fulfill(json=self.applicability(document))
        if resource == "reviews" and document == MATERIAL:
            return self.review(route, parts[5], method)
        if resource == "proof-case" and document == MATERIAL:
            return self.case_request(route, parse_qs(url.query), method)
        return route.fulfill(status=404, json=dict(code="unexpected_fixture_request"))

    def review(self, route, assertion, method):
        """Keep versioned review changes separate from case operations."""
        claim = next(c for c in operand(MATERIAL, self.review_version)["assertions"] if c["assertionId"] == assertion)
        if method == "POST":
            self.review_posts.append(route.request.post_data_json)
            self.review_version += 1
            self.generation += 1
            self.review_head = self.review_posts[-1] | {"version": self.review_version}
            return route.fulfill(json=self.review_head)
        return route.fulfill(json=dict(documentId=MATERIAL, assertionId=assertion, projectionVersion=1,
                                       source=claim["assertion"], version=self.review_version,
                                       latestDecision=self.review_head, history=[]))

    def case_request(self, route, query, method):
        """Store an exact committed payload before losing its first acknowledgement if requested."""
        source = query.get("sourceDocumentId", [None])[0]
        if method == "GET":
            self.gets.append(query)
            return route.fulfill(json=self.case(FIRST if self.wrong_source else source))
        payload = route.request.post_data_json
        self.posts.append((query, payload))
        key = payload["operationId"]
        if key in self.journal:
            earlier, acknowledgement = self.journal[key]
            assert earlier == payload, "Changed replay request"
            return route.fulfill(json=acknowledgement)
        if payload["caseId"] != self.case_id or payload["expectedDigest"] != self.digest:
            return route.fulfill(status=409, json=dict(code="proof_case_changed", status=409))
        if payload["action"] == "link":
            assert source and payload["assertions"] == assertion_refs(source), "Wrong source pins"
        acknowledgement = dict(action=payload["action"], operationId=key, eventId=key, lineId=LINE)
        self.journal[key] = payload, acknowledgement
        self.generation += 1
        if self.lose_next_ack:
            self.lose_next_ack = False
            return route.abort("connectionreset")
        return route.fulfill(json=acknowledgement)
