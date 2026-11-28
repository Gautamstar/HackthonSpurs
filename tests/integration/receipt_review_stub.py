"""Fixed, invented T6 browser responses, with no live server or provider."""
from collections import defaultdict
from urllib.parse import parse_qs, urlsplit
import uuid

RECEIPT = "11111111-1111-4111-8111-111111111111"
PDF = "22222222-2222-4222-8222-222222222222"
INTERLEAVED = "99999999-9999-4999-8999-999999999999"
ADMIN = "33333333-3333-4333-8333-333333333333"
READER = "44444444-4444-4444-8444-444444444444"
SHEET = "Fixture A & B #1"
COST, ORIGIN, USD, PART, OTHER_PART, MISSING_COST, PAGE, ALTERNATIVE_A, ALTERNATIVE_B = (
    f"{number:064x}" for number in range(1, 10)
)


def citation(address, text, cache=False):
    """Construct a native citation from a literal A1 address and cell text."""
    return {"locator": {"kind": "cells", "sheet": SHEET, "range": address}, "excerpt": text,
            "cellSource": "formulaCache" if cache else "literal"}


def candidate(field, evidence, value, unit=None, status="candidate", raw=None):
    """Construct a reviewed API source, preserving raw text separate from normalization."""
    return {"field": field, "rawValue": raw or evidence[0]["excerpt"], "normalizedValue": value,
            "unit": unit, "status": status, "evidence": evidence}


CAD_CELL = citation("B2", "914.28", True)
CAD_HEAD = citation("B1", "Unit cost CAD")
PAGE_CITE = {"locator": {"kind": "page", "page": 1}, "excerpt": "Invoice number: INV-FX1"}
SOURCES = {
    PART: candidate("partId", [citation("A2", "SYNTHETIC-PART"), citation("A1", "Part ID")], "SYNTHETIC-PART"),
    COST: candidate("unitCost", [CAD_CELL, CAD_HEAD], "914.28", "CAD"),
    ORIGIN: candidate("declaredOrigin", [citation("C2", "unknown"), citation("C1", "Origin")], None, status="unresolved"),
    MISSING_COST: candidate("partId", [citation("A3", "SYNTHETIC-GAP"), citation("A1", "Part ID")], "SYNTHETIC-GAP"),
    OTHER_PART: candidate("partId", [citation("E2", "SYNTHETIC-OTHER"), citation("E1", "Part ID")], "SYNTHETIC-OTHER"),
    ALTERNATIVE_A: candidate("declaredOrigin", [citation("G2", "CA"), citation("G1", "Origin")], "CA", status="conflict"),
    ALTERNATIVE_B: candidate("declaredOrigin", [citation("H2", "MX"), citation("H1", "Origin")], "MX", status="conflict"),
    **{f"{n:064x}": candidate("partId", [citation(f"A{n}", f"FIXTURE-{n}"), citation("A1", "Part ID")],
                             f"FIXTURE-{n}") for n in range(10, 31)},
    USD: candidate("unitCost", [citation("F2", "50.00"), citation("F1", "Unit cost USD")], "50.00", "USD"),
}


def reading(receipt):
    """Return an original synthetic workbook or one authentic-shaped printed page, with distinct provenance."""
    if receipt == PDF:
        return {"documentId": receipt, "version": "1", "readerVersion": "spur/1:synthetic", "warnings": [],
                "fragments": [{"method": "ocr", "locator": PAGE_CITE["locator"], "text": PAGE_CITE["excerpt"]}]}
    citations = {item["locator"]["range"]: item for source in SOURCES.values() for item in source["evidence"]}
    fragments = [{"locator": item["locator"], "text": item["excerpt"], "method": "native",
                  "cell": {"kind": "number" if address in ["B2", "F2"] else "text", "source": item["cellSource"]}}
                 for address, item in citations.items()]
    return {"documentId": receipt, "version": "1", "readerVersion": "workbook/1", "warnings": [], "fragments": fragments,
            "workbook": {"sheets": [
                {"name": "Earlier sheet", "visibility": "visible", "nonValueCells": []},
                {"name": SHEET, "visibility": "visible", "nonValueCells": []},
            ]}}


class ReviewStub:
    """Answer T6 requests and retain authoritative synthetic events across page navigation."""

    def __init__(self):
        """Set up independent event state for the current test."""
        self.events = defaultdict(list)
        self.posts = []
        self.reads = []
        self.write_failure = None
        self.list_problem = None
        self.detail_problem = None
        self.exclude = set()

    def append(self, receipt, assertion, action="accept", **fields):
        """Describe a decision persisted by this test actor, including optional correction fields."""
        history = self.events[receipt, assertion]
        event = {"action": action, "version": len(history) + 1, "operationId": str(uuid.uuid4()),
                 "correctedValue": None, "correctedUnit": None, "reason": None,
                 "actorId": ADMIN, "decidedAt": "2026-01-01T00:00:00Z", **fields}
        history.append(event)
        return event

    @staticmethod
    def problem(route, status, code):
        """Return the stable documented code but never application copy from a server title."""
        route.fulfill(status=status, json={"status": status, "code": code, "title": "MUST NOT DISPLAY RAW TITLE"})

    def summary(self, receipt, assertion, source):
        """Build the latest versioned view while retaining the same original source."""
        events = self.events[receipt, assertion]
        return {"assertionId": assertion, "version": len(events), "latestDecision": events[-1] if events else None,
                "source": source}

    def write(self, route, receipt, assertion, role):
        """Enforce actor/header, version and replay, with bounded injected HTTP and network failures."""
        if role != "admin":
            return self.problem(route, 403, "forbidden")
        assert route.request.header_value("x-workspace-request") == "1"
        assert route.request.header_value("cookie") is not None
        request = route.request.post_data_json
        assert uuid.UUID(request["operationId"]).version == 4
        assert set(request) <= {"action", "expectedVersion", "operationId", "reason", "correctedValue", "correctedUnit"}
        self.posts.append(request)
        failure, self.write_failure = self.write_failure, None
        if isinstance(failure, tuple):
            return self.problem(route, *failure)
        history = self.events[receipt, assertion]
        existing = next((event for event in history if event["operationId"] == request["operationId"]), None)
        if existing:
            return route.fulfill(json=existing)
        if len(history) != request["expectedVersion"]:
            return self.problem(route, 409, "review_version_conflict")
        event = self.append(receipt, assertion, **{k: v for k, v in request.items() if k != "expectedVersion"})
        if failure == "lost":
            return route.abort("connectionreset")
        if failure == "lost_then_superseded":
            self.append(receipt, assertion, "reject")
            return route.abort("connectionreset")
        if failure == "detail_unavailable":
            self.detail_problem = (503, "unknown_error")
        return route.fulfill(json=event)

    def handle(self, route):
        """Serve only stub routes; browsers never contact a live API or a non-loopback network target."""
        url = urlsplit(route.request.url)
        if url.hostname != "127.0.0.1":
            return route.abort()
        if not url.path.startswith("/api/"):
            return route.continue_()
        segments = url.path.strip("/").split("/")
        role = "reader" if "role=reader" in (route.request.header_value("cookie") or "") else "admin"
        self.reads.append((route.request.method, url.path, url.query, route.request.header_value("accept-language")))
        if segments == ["api", "auth", "me"]:
            return route.fulfill(json={"id": ADMIN if role == "admin" else READER, "username": role,
                                       "displayName": "Synthetic " + role, "active": True, "role": role})
        if segments == ["api", "documents"] and route.request.method == "GET":
            return self.inventory(route, parse_qs(url.query))
        if len(segments) < 3 or segments[1] != "documents":
            return self.problem(route, 404, "document_not_found")
        receipt = segments[2]
        if receipt not in (RECEIPT, PDF):
            return self.problem(route, 404, "document_not_found")
        if len(segments) == 3:
            return route.fulfill(json={"id": receipt, "state": "Completed", "attempt": 1})
        if segments[3] == "result":
            return route.fulfill(json=reading(receipt))
        if segments[3] == "index":
            return route.fulfill(json={"id": receipt, "state": "NotApplicable", "attempt": 0, "chunkCount": 0})
        if segments[3] != "reviews":
            return self.problem(route, 404, "document_not_found")
        sources = SOURCES if receipt == RECEIPT else {PAGE: candidate("invoiceNumber", [PAGE_CITE], "INV-FX1")}
        query = parse_qs(url.query)
        limit = int(query.get("limit", ["25"])[0])
        if len(segments) == 4:
            if self.list_problem:
                return self.problem(route, *self.list_problem)
            offset = int(query.get("offset", ["0"])[0])
            items = [(name, source) for name, source in sources.items() if name not in self.exclude]
            end = min(offset + limit, len(items))
            return route.fulfill(json={"documentId": receipt, "projectionVersion": 1,
                                       "items": [self.summary(receipt, name, source) for name, source in items[offset:end]],
                                       "nextOffset": end if end < len(items) else None})
        assertion = segments[4]
        if assertion not in sources:
            return self.problem(route, 404, "review_assertion_not_found")
        if len(segments) == 6:
            return self.write(route, receipt, assertion, role)
        if self.detail_problem:
            return self.problem(route, *self.detail_problem)
        start = int(query.get("afterVersion", ["0"])[0])
        history = self.events[receipt, assertion]
        end = min(start + limit, len(history))
        return route.fulfill(json={**self.summary(receipt, assertion, sources[assertion]), "documentId": receipt,
                                   "projectionVersion": 1, "history": history[start:end],
                                   "nextAfterVersion": end if end < len(history) else None})

    @staticmethod
    def inventory(route, query):
        """Insert a newer receipt after page one; offset would repeat a row but the cursor cannot."""
        cursor = query.get("cursor", [None])[0]
        offset = int(query.get("offset", ["0"])[0])
        ordered = [INTERLEAVED, PDF, RECEIPT] if cursor or offset else [PDF, RECEIPT]
        boundary = ordered.index(cursor) + 1 if cursor else offset
        receipt = ordered[boundary]
        media = "application/pdf" if receipt != RECEIPT else (
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
        )
        return route.fulfill(json={"items": [{"id": receipt, "mediaType": media, "state": "Completed",
                                             "createdAt": "2026-01-01T00:00:00Z", "sendToOcr": receipt != RECEIPT}],
                                   "nextOffset": boundary + 1 if not cursor and boundary < len(ordered) - 1 else None,
                                   "nextCursor": receipt if boundary < len(ordered) - 1 else None})
