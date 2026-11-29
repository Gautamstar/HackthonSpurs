"""Browser controls for read-only recorded origin disagreements, independent of the action form."""
from urllib.parse import parse_qs, urlsplit

from playwright.sync_api import expect

from proof_case_browser_stub import CaseBrowserStub, FIRST, KEYS, MATERIAL, fiche


def cited_value(sheet, cell, literal):
    """Return a fixture's verbatim printed country at its independent native sheet and cell."""
    return [dict(excerpt=literal, cellSource="literal", locator=dict(kind="cells", sheet=sheet, range=cell))]


class RecordedOriginStub(CaseBrowserStub):
    """Report a restricted real-shaped link without synthesizing any mutation or decision."""
    def __init__(self, role):
        """Start an empty count of non-read API methods for this synthetic reader's session."""
        super().__init__(role)
        self.writes = []

    def respond(self, route):
        """Observe attempts to mutate any private API, including routes not handled by the underlying stub."""
        path = urlsplit(route.request.url).path
        if path.startswith("/api/") and route.request.method not in ("GET", "HEAD"):
            self.writes.append((route.request.method, path))
        return super().respond(route)

    def applicability(self, document):
        """Return checks oriented to document's side, not permanently fixed to the material or declaration."""
        payload = super().applicability(document)
        material = cited_value("BOM", "K4", "Canada")
        declaration = cited_value("Declaration", "E5", "China")
        left, right = (material, declaration) if document == MATERIAL else (declaration, material)
        use, = payload["recordedUses"]
        use.update(state="restricted", reasons=["origin_bom_review_required"], declaredOriginCheck={
            "field": "declaredOrigin", "equal": False, "source": left, "target": right})
        return payload


class RecordedOriginCases:
    """Exercise the saved-link presentation through the compiled UI, with no provider or private data."""
    def test_recorded_conflict_shows_two_sources_in_their_own_receipts(self):
        """A reader can identify the uncounted link and compare both immutable sources from either direction."""
        for here, other in ((MATERIAL, FIRST), (FIRST, MATERIAL)):
            with self.subTest(here=here):
                page, stub = self.page("reader", fiche(here), RecordedOriginStub)
                record = page.locator(".fiche-relations > ul").first.locator(":scope > li")
                expect(record.get_by_text("Restricted", exact=True)).to_be_visible()
                expect(record.get_by_text("This link does not count yet.", exact=False)).to_be_visible()
                record.get_by_text("Compare cited values", exact=True).press("Enter")
                expect(record.get_by_role("heading", name="Declared origin · Values differ", exact=True)).to_be_visible()
                boxes = record.locator(".fiche-evidence")
                expect(boxes).to_have_count(2)
                for i, document in enumerate((here, other)):
                    sheet, cell, literal = ("BOM", "K4", "Canada") if document == MATERIAL else ("Declaration", "E5", "China")
                    item = boxes.nth(i)
                    expect(item.get_by_text(literal, exact=True)).to_be_visible()
                    route = urlsplit(item.get_by_role("link").get_attribute("href")).fragment
                    path, query = route.split("?")
                    self.assertEqual(path, f"/documents/{document}/cell")
                    self.assertEqual(parse_qs(query), dict(sheet=[sheet], range=[cell], rowKey=[KEYS[document]], projectionVersion=["1"]))
                self.assertEqual(stub.writes, [])

    def test_legacy_record_without_a_paired_origin_has_no_invented_comparison(self):
        """A saved link from the earlier wire format remains inspectable without a fabricated origin check."""
        page, _ = self.page("reader", fiche(MATERIAL))
        record = page.locator(".fiche-relations > ul").first.locator(":scope > li")
        expect(record.get_by_text("Currently usable", exact=True)).to_be_visible()
        expect(record.get_by_text("Compare cited values", exact=True)).to_have_count(0)
        expect(record.get_by_text("This link does not count yet.", exact=False)).to_have_count(0)
