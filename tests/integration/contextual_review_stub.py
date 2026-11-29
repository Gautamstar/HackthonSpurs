"""Exact review-head and network fault fixtures for the contextual editor browser regression."""
from urllib.parse import urlsplit

from proof_case_browser_stub import BASE, CaseBrowserStub


class ContextualReviewStub(CaseBrowserStub):
    """Keep claims independent by receipt and assertion, returning only synthetic browser responses."""

    def __init__(self):
        """Create an administrator fixture with independent control of reads, writes, and acknowledgements."""
        super().__init__("admin")
        self.heads = {}
        self.hold_read = False
        self.held = None
        self.fail_read = False
        self.lose_ack = False
        self.fail_head_after_ack = False

    def case(self, source):
        """Decorate a long case with current exact per-claim heads and extra cited context."""
        view = super().case(source)
        for operand in [view["target"], view["source"]]:
            if not operand:
                continue
            for claim in operand["assertions"]:
                if head := self.heads.get((operand["documentId"], claim["assertionId"])):
                    claim.update(version=head["version"], reviewAction=head["action"],
                                 reviewedValue=head.get("correctedValue") or claim["reviewedValue"])
                original = claim["assertion"]["evidence"][0]
                claim["assertion"]["evidence"] += [original | dict(
                    locator=original["locator"] | {"range": f"{column}3"}, excerpt=f"Invented heading {column}")
                    for column in ("B", "C", "D")]
        return view

    def respond(self, route):
        """Intercept only first-party assertion endpoints, passing all other fixture routes to the base."""
        url = urlsplit(route.request.url)
        parts = url.path.split("/")
        if url.netloc == urlsplit(BASE).netloc and len(parts) >= 6 and parts[1:3] == ["api", "documents"] and parts[4] == "reviews":
            document, assertion = parts[3], parts[5]
            return self.exact_review(route, document, assertion)
        return super().respond(route)

    def exact_review(self, route, document, assertion):
        """Return exact cited review or persist a versioned operation before intentionally dropping its acknowledgement."""
        view = self.case(document)
        row = view["target"] if view["target"]["documentId"] == document else view["source"]
        claim = next(c for c in row["assertions"] if c["assertionId"] == assertion)
        address = (document, assertion)
        head = self.heads.get(address)
        if route.request.method == "GET":
            body = dict(documentId=document, assertionId=assertion, projectionVersion=1, source=claim["assertion"],
                        version=claim["version"], latestDecision=head, history=[head] if head else [])
            if self.hold_read:
                self.hold_read = False
                self.held = (route, body)
                return None
            if self.fail_read:
                self.fail_read = False
                return route.fulfill(status=503, json=dict(status=503, code="service_unavailable"))
            return route.fulfill(json=body)
        body = route.request.post_data_json
        self.review_posts.append((address, body))
        if not head or head["operationId"] != body["operationId"]:
            if body["expectedVersion"] != claim["version"]:
                return route.fulfill(status=409, json=dict(status=409, code="review_version_conflict"))
            head = self.heads[address] = body | {"version": claim["version"] + 1}
            self.generation += 1
        if self.lose_ack:
            self.lose_ack = False
            return route.abort("connectionreset")
        if self.fail_head_after_ack:
            self.fail_head_after_ack = False
            self.fail_read = True
        return route.fulfill(json=head)

    def release_read(self):
        """Resolve a deliberately held exact review GET when the test has observed its pending focus."""
        assert self.held
        route, body = self.held
        self.held = None
        route.fulfill(json=body)
