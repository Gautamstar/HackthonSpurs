"""Serve a literal BOM/source dispute and optional independently eligible history to compiled UI tests."""
from urllib.parse import urlsplit

from proof_case_browser_stub import CREATED, FIRST, LINE, MATERIAL, CaseBrowserStub, reference

BLOCKER = "applicability_origin_conflict"
SHEET = {MATERIAL: "BOM", FIRST: "Declaration"}
ROW_CELL = {MATERIAL: "A4", FIRST: "A5"}
ORIGIN_CELL = {MATERIAL: "K4", FIRST: "E5"}
PRINTED = {MATERIAL: "Canada", FIRST: "China"}


def placed(sheet, cell, excerpt):
    """Locate the given workbook literal without borrowing another receipt's coordinates."""
    return dict(locator=dict(kind="cells", sheet=sheet, range=cell), excerpt=excerpt, cellSource="literal")


class SelectedOriginConflictStub(CaseBrowserStub):
    """Expose the exact blocker wire and refuse any writes from the read-only journeys."""
    def __init__(self, role, *, historical=False, source_pdf=False, missing_value=False):
        """Install one of the immutable fresh, archived, PDF or missing-citation cases."""
        super().__init__(role)
        self.historical = historical
        self.source_pdf = source_pdf
        self.missing_value = missing_value
        self.writes, self.technical_reads = [], []

    def case(self, source):
        """Expose conflicting immutable literals but identical latest reviewed values in both receipts."""
        view = super().case(source)
        if source != FIRST:
            return view
        left = view["target"]
        right = view["source"]
        base = right["assertions"][-1]
        assert base["field"] == "declaredOrigin"
        left["assertions"].append(base | {"assertionId": "c" * 64})
        for document, row in ((MATERIAL, left), (FIRST, right)):
            claim = row["assertions"][-1]
            evidence = [placed(SHEET[document], "K1", PRINTED[document]),  # Same literal outside the selected physical row.
                        placed(SHEET[document], ROW_CELL[document], "other value"),
                        placed(SHEET[document], ORIGIN_CELL[document], PRINTED[document])]
            row["locator"] = dict(kind="cells", sheet=SHEET[document], range=ROW_CELL[document],
                                  row=int(ROW_CELL[document][1:]))
            fields = dict(field="declaredOrigin", rawValue=PRINTED[document], normalizedValue="CA" if document == MATERIAL else "CN",
                          status="candidate", unit=None, evidence=evidence)
            if document == FIRST and self.missing_value:
                fields["evidence"] = evidence[:2]
            if document == FIRST and self.source_pdf:
                row["locator"] = dict(kind="page", page=2, fragment=2, line=3)
                fields.update(rowContext=dict(page=2, fragmentOrdinal=2, headerLine=2, rowLine=3, geometry=False),
                              evidence=[dict(locator=dict(kind="page", page=2), excerpt="SYN-SPACER | China"),
                                        dict(locator=dict(kind="page", page=2), excerpt="Part | Origin")])
            claim.update(assertion=fields, reviewAction="correct", reviewedValue="MX", version=2)
        view.update(blockers=[BLOCKER, "proof_case_source_unconfirmed"], availableActions=["rely"])
        if self.historical:
            # Supply one independently eligible recorded source at the exact selected assertion and review head.
            comparison = view["proof"]["comparisons"][0]
            selected = comparison["sources"][0]
            selected.update(version=2, source=right["assertions"][-1]["assertion"], value="MX")
            comparison.update(status="conflict", sources=[selected])
            view["proof"]["trackerOriginAuthorizations"] = [
                dict(linkId=selected["linkId"], assertionId=selected["assertionId"], version=2, eligible=True)]
            # Deliberately inconsistent advisory actions must never be exposed for this conflicting pair.
            view["availableActions"] += ["link", "renew"]
            view["renewableLinkId"] = selected["linkId"]
        else:
            view["proof"].update(comparisons=[], links=[], trackerOriginAuthorizations=[])
        return view

    def applicability(self, document):
        """Return a restricted new pair, not a recorded use or an automatic comparison case."""
        result = super().applicability(document)
        if not self.historical:
            result["recordedUses"] = []
        counterpart = FIRST if document == MATERIAL else MATERIAL
        result["suggestions"] = [dict(target=reference(counterpart), state="restricted", checks=[], reasons=[BLOCKER])]
        return result

    def respond(self, route):
        """Use the synthetic original cells or PDF transcript when the user opens an actual citation."""
        url = urlsplit(route.request.url)
        method = route.request.method
        if url.path.startswith("/api/") and method not in ("GET", "HEAD"):
            self.writes.append((method, url.path))
            return route.fulfill(status=409)
        for document in (MATERIAL, FIRST):
            prefix = f"/api/documents/{document}"
            if url.path == prefix:
                return route.fulfill(json=dict(id=document, state="Completed", attempt=1))
            if url.path == prefix + "/index-status":
                return route.fulfill(json=dict(id=document, state="NotApplicable", attempt=0, chunkCount=0))
            if url.path != prefix + "/result":
                continue
            self.technical_reads.append(document)
            if document == FIRST and self.source_pdf:
                fragments = [dict(method="ocr", locator=dict(kind="page", page=page), text=body) for page, body in
                             ((1, "Unrelated technical page"), (2, "Issued declaration\nPart | Origin\nSYN-SPACER | China"))]
                return route.fulfill(json=dict(documentId=document, version="1", readerVersion="pdf-local/1",
                                               fragments=fragments, warnings=[]))
            fragments = [item["locator"] for item in [placed(SHEET[document], "K1", ""),
                         placed(SHEET[document], ROW_CELL[document], ""), placed(SHEET[document], ORIGIN_CELL[document], "")]]
            cells = [dict(method="native", locator=locator, text=text, cell=dict(kind="text", source="literal"))
                     for locator, text in zip(fragments, ("not the source", "SYN-SPACER", PRINTED[document]), strict=True)]
            return route.fulfill(json=dict(documentId=document, version="1", readerVersion="workbook/1", fragments=cells,
                                           warnings=[], workbook=dict(sheets=[dict(name=SHEET[document], visibility="visible", nonValueCells=[])])))
        return super().respond(route)
