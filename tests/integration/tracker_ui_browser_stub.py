"""Serve invented scoped tracker observations to Chrome running the compiled production frontend."""
from urllib.parse import parse_qs, urlencode, urlsplit

from proof_case_browser_stub import BASE, CREATED, FIRST, MATERIAL, SECOND, CaseBrowserStub, reference

BOM = MATERIAL
COSTING = "10000000-0000-4000-8000-000000000088"
CAPTURE = "10000000-0000-4000-8000-000000000099"
FP = "3" * 64
PARTS = ["SYN-FLANGE", "SYN-SPACER", "SYN-PLATE", "SYN-GUARD", "SYN-BRACKET", "SYN-BOLT", "SYN-STOP"]
WEIGHTS = [689.80, 80, 70, 60, 40, 35, 25.20]
PRODUCT = "SYN-ROTOR + A"


def address(revision="R1", with_optional=True):
    """Build a scoped address, optionally including a costing receipt and an exact captured statement."""
    query = dict(bomReceiptId=BOM, productKey=PRODUCT, revision=revision)
    if with_optional:
        query.update(costingReceiptId=COSTING, webReceiptId=CAPTURE, webLine="1:3")
    return BASE + "/#/products/tracker?" + urlencode(query)


def citation(cell):
    """Locate a native BOM coordinate on the physical synthetic fixture sheet."""
    return dict(documentId=BOM, sheet="Fixture", cells=[cell])


def pin(index, fingerprint=FP):
    """Name the physical row and its current exact publication without using visible business names."""
    return dict(documentId=BOM, rowKey=f"BOM/{index + 4}/1", sourceFingerprint=fingerprint, projectionVersion=1)


def cost(amount, index, currency="CAD"):
    """Return a reported native amount on the one allowed material denominator basis."""
    return dict(amount=amount, currency=currency, basis="material_per_finished_unit", source=citation(f"G{index + 4}"))


def input_row(index, amount, documented, fingerprint):
    """Keep populated and absent evidence distinct, including a row that matches multiple published bands."""
    return dict(lineId=str((index + 1) * 10), partId=PARTS[index], description=f"Invented material {index + 1}",
                quantity=1, unit="EA", lotId=f"LOT-{index + 1}", supplierId=f"SUP-{index + 1}",
                supplier="Example vendor", unitCost=None, extendedCost=cost(amount, index), source=citation(f"A{index + 4}"),
                originStatus="regional" if documented else "unknown", originCountry="CA" if documented else None,
                originIssue=None if documented else "origin_unlinked", originProofs=[], proofLineId=None,
                suggestedHs=dict(value="8302.30?", source=citation(f"H{index + 4}")),
                observation=None if index in [2, 3] else pin(index, fingerprint),
                observationIssue="observation_ambiguous" if index == 2 else "observation_unavailable" if index == 3 else None)


class TrackerUiStub(CaseBrowserStub):
    """Allow private fixture reads and record every attempted mutation before responding."""
    def __init__(self, role):
        super().__init__(role)
        self.reads, self.observations, self.applicability_reads, self.writes, self.external = [], [], [], [], []
        self.mode = "normal"
        self.linked = False
        self.tracker_fingerprint = FP
        self.served_fingerprint = FP
        self.reject_old_pin = False

    def tracker(self, query):
        """Declare evidence coverage independently from the published row references."""
        rev = query["revision"][0]
        weights = [120] if rev == "R2" else WEIGHTS
        reviewed = self.linked and rev == "R1"
        rows = [input_row(i, amount, reviewed and i == 0, self.tracker_fingerprint) for i, amount in enumerate(weights)]
        total, supported = sum(weights), 689.80 if reviewed else 0
        result = dict(productKey=PRODUCT, revision=rev, bomReceiptId=BOM, costingReceiptId=query.get("costingReceiptId", [None])[0],
                      bomRevision=None, finishedUnitCost=None, costCompatibility="not_selected",
                      currency="CAD", denominatorComplete=True, totalValue=total, knownValue=total, regionalValue=supported,
                      nonRegionalValue=0, unknownOriginValue=total - supported, evidenceCoveragePercent=round(100 * supported / total, 2),
                      regionalEvidencePercent=round(100 * supported / total, 2), costedLineCount=len(weights),
                      missingCostLineCount=0, lines=rows, issues=[], asOf="2026-11-29",
                      costBasisDate=dict(date="2026-11-01", source=citation("A12")), priorityIndex=1 if reviewed else 0)
        if self.mode == "currency":
            rows[1]["extendedCost"] = cost(80, 1, "USD")
            result.update(currency=None, denominatorComplete=False, totalValue=None, knownValue=None, regionalValue=None,
                          unknownOriginValue=None, regionalEvidencePercent=None, evidenceCoveragePercent=None,
                          issues=["material_currency_mismatch"])
            # Keep a deliberately invalid index so the frontend must reject the advisory.
        elif self.mode == "zero":
            for i, line in enumerate(rows):
                line["extendedCost"] = cost(0, i)
            result.update(totalValue=0, knownValue=0, regionalValue=0, unknownOriginValue=0, regionalEvidencePercent=None,
                          evidenceCoveragePercent=None, issues=["material_zero_denominator"])
        elif self.mode == "zero_unknown":
            rows = [input_row(0, 100, True, FP), input_row(1, 0, False, FP)]
            result.update(lines=rows, totalValue=100, knownValue=100, regionalValue=100, unknownOriginValue=0,
                          regionalEvidencePercent=100, evidenceCoveragePercent=100, costedLineCount=2, priorityIndex=None)
        elif self.mode == "legacy":
            for key in ["asOf", "costBasisDate", "priorityIndex"]:
                result.pop(key)
            for line in rows:
                for key in ["observation", "observationIssue"]:
                    line.pop(key)
        elif self.mode == "no_pin":
            rows[0].update(observation=None, observationIssue="observation_unavailable")
        elif self.mode == "mismatch":
            result["revision"] = "OTHER-SCOPE"
        return result

    def respond(self, route):
        """Serve fixture data only; capture API callers and fail closed on denied or stale reads."""
        url = urlsplit(route.request.url)
        if url.netloc != urlsplit(BASE).netloc:
            self.external.append((url.netloc, route.request.resource_type, route.request.method))
            return route.abort()
        if url.path.startswith("/api/") and route.request.method not in {"GET", "HEAD"}:
            self.writes.append(url.path)
            return route.fulfill(status=405)
        if url.path == "/api/auth/me" and self.role == "anonymous":
            return route.fulfill(status=401, json=dict(status=401, code="authentication_required"))
        query = parse_qs(url.query)
        if url.path == "/api/product-lines/tracker":
            self.reads.append(query)
            if self.mode == "forbidden":
                return route.fulfill(status=403, json=dict(status=403, code="forbidden"))
            return route.fulfill(json=self.tracker(query))
        if url.path == f"/api/documents/{BOM}/observations":
            self.observations.append(query)
            row_key = query.get("rowKey", [""])[0]
            idx = next((i for i in range(len(PARTS)) if row_key == pin(i)["rowKey"]), None)
            if idx is None or (self.reject_old_pin and query.get("sourceFingerprint") != [self.served_fingerprint]):
                return route.fulfill(status=409, json=dict(status=409, code="document_observation_version_unavailable"))
            row = dict(**pin(idx, self.served_fingerprint), kind="material", locator=dict(kind="cells", sheet="Fixture", range=f"A{idx + 4}"),
                       label=PARTS[idx] if self.served_fingerprint == FP else "Replacement publication should not be shown",
                       issues=[], fields=[], scopeKey="fixture")
            return route.fulfill(json=dict(documentId=BOM, projectionVersion=1, sourceFingerprint=self.served_fingerprint,
                                           status="available", readingState="Completed", createdAt=CREATED, items=[row], nextCursor=None))
        if url.path == f"/api/documents/{BOM}/applicability":
            self.applicability_reads.append(query)
            row = next(i for i in range(len(PARTS)) if query["rowKey"][0] == pin(i)["rowKey"])
            view = self.applicability(BOM)
            view["source"] = reference(BOM) | pin(row, self.served_fingerprint)
            view["recordedUses"][0]["target"] = reference(FIRST)
            view["suggestions"][0]["target"] = reference(SECOND)
            return route.fulfill(json=view)
        if url.path == f"/api/documents/{CAPTURE}/result":
            return route.fulfill(json=dict(documentId=CAPTURE, version="1", readerVersion="fixture", warnings=[],
                fragments=[dict(locator=dict(kind="page", page=1), method="native",
                    text="Source URL: https://example.test/vendor\nCaptured: 2026-10-29\nSynthetic website claim for inspection")]))
        if url.path == f"/api/documents/{BOM}":
            return route.fulfill(json=dict(id=BOM, state="Completed", attempt=1))
        if url.path == f"/api/documents/{BOM}/index-status":
            return route.fulfill(json=dict(id=BOM, state="NotApplicable", attempt=0, chunkCount=0))
        if url.path == f"/api/documents/{BOM}/result":
            return route.fulfill(json=dict(documentId=BOM, version="1", readerVersion="fixture", warnings=[],
                workbook=dict(sheets=[dict(name="Fixture", visibility="visible", nonValueCells=[])]),
                fragments=[dict(locator=dict(kind="cells", sheet="Fixture", range=f"A{idx + 4}"), method="native",
                                text=part, cell=dict(kind="text", source="literal"))
                           for idx, part in enumerate(PARTS)]))
        return super().respond(route)
