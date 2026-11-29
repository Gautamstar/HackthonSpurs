"""Synthetic workspace aggregate and deliberately truncated optional legacy inventory."""
from urllib.parse import urlsplit

from proof_case_browser_stub import BASE, CREATED, KEYS, MATERIAL, CaseBrowserStub

SUMMARY = "/api/workspace/automation-summary"
INVENTORY = "/api/documents"
SAMPLE = dict(totalDocuments=123, availableDocuments=73, partialDocuments=21, pendingDocuments=15,
              unavailableDocuments=8, unclassifiedDocuments=6)
ZERO = dict.fromkeys(SAMPLE, 0)


class AutomationFixture(CaseBrowserStub):
    """Serve global counts independently from a deliberately truncated legacy inventory."""

    def __init__(self, role, *, payload=SAMPLE, held=False, resume=False):
        """Select a role, initial counts, and optional blocked first read or saved continuation."""
        super().__init__(role)
        self.payload, self.held, self.resume = payload, held, resume
        self.authenticated = True
        self.summary_status = 200
        self.requests = []
        self.release = None

    def respond(self, route):
        """Observe all API traffic and return only synthetic Workspace or existing fixture responses."""
        url = urlsplit(route.request.url)
        method = route.request.method
        if url.netloc == urlsplit(BASE).netloc and url.path.startswith("/api/"):
            self.requests.append((method, url.path, url.query))
            if url.path == "/api/auth/me" and not self.authenticated:
                return route.fulfill(status=401, json=dict(code="unauthorized"))
            if method == "GET" and url.path == SUMMARY:
                if self.held:
                    self.release = lambda: route.fulfill(json=self.payload, status=self.summary_status)
                    return
                return route.fulfill(json=self.payload, status=self.summary_status)
            if method == "GET" and url.path == INVENTORY:
                return route.fulfill(json=dict(items=[
                    dict(id=MATERIAL, state="Completed", mediaType="application/pdf", createdAt=CREATED, sendToOcr=False),
                ], nextOffset=1, nextCursor="not-the-next-page"))
            if method == "GET" and url.path == f"{INVENTORY}/{MATERIAL}":
                return route.fulfill(json=dict(id=MATERIAL, state="Completed", attempt=1, sourceName="invented.pdf"))
            if method == "GET" and url.path == f"{INVENTORY}/{MATERIAL}/result":
                return route.fulfill(json=dict(documentId=MATERIAL, version="1", readerVersion="synthetic",
                                              fragments=[], warnings=[]))
            if method == "GET" and url.path == "/api/workspace/continuation" and self.resume:
                return route.fulfill(json=dict(state="ready", version=1, target=dict(
                    kind="row", documentId=MATERIAL, rowKey=KEYS[MATERIAL], projectionVersion=1)))
        return super().respond(route)
