"""Exercise newly restricted proof cases in the compiled product, not mock product mode."""
import os
import unittest
from pathlib import Path
from urllib.parse import parse_qs, urlsplit

from playwright.sync_api import expect, sync_playwright

from proof_case_browser_stub import DIST, FIRST, KEYS, MATERIAL, fiche
from selected_origin_conflict_stub import BLOCKER, ORIGIN_CELL, SHEET, SelectedOriginConflictStub

PAIR = "The selected originals disagree on origin"
FORM = "Record a decision"


class SelectedOriginConflictUi(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Launch installed Chrome against the built product and only synthetic private endpoints."""
        if not (DIST / "index.html").is_file():
            raise RuntimeError("Build the production frontend before running this test.")
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def page(self, role, locale="en-US", mobile=False, direct=False, **scenario):
        """Open a fresh fixture account, starting from the row or an exact private pair bookmark."""
        context = self.browser.new_context(locale=locale, service_workers="block", color_scheme="light" if mobile else "dark",
                                           viewport=dict(width=390, height=844) if mobile else dict(width=1280, height=800))
        self.addCleanup(context.close)
        stub = SelectedOriginConflictStub(role, **scenario)
        context.route("**/*", stub.respond)
        page = context.new_page()
        start = fiche(MATERIAL, case="proof", sourceDocumentId=FIRST, sourceRowKey=KEYS[FIRST],
                      sourceProjectionVersion=1) if direct else fiche(MATERIAL)
        page.goto(start)
        if not direct:
            page.get_by_role("link", name="Compare this source for the input", exact=True).press("Enter")
        return page, stub

    def capture(self, page, name):
        """Optionally retain a synthetic visual check under a local ignored directory."""
        target = os.environ.get("SPURS_SELECTED_ORIGIN_VISUAL")
        if not target:
            return
        folder = Path(target)
        folder.mkdir(parents=True, exist_ok=True)
        page.screenshot(path=str(folder / f"{name}.png"), animations="disabled")

    def test_conflicting_pair_reads_exact_workbook_values_without_linking_after_review(self):
        """Enter from a restricted suggestion and inspect both distinct physical cells while the case stays open."""
        page, stub = self.page("admin")
        pair = page.get_by_role("region", name=PAIR, exact=True)
        expect(pair.get_by_text("This pair cannot be linked or renewed.", exact=False)).to_be_visible()
        expect(pair.get_by_text("eligible corrected or replacement source", exact=False)).to_be_visible()
        expect(pair.get_by_text("As printed: Canada", exact=True)).to_be_visible()
        expect(pair.get_by_text("As printed: China", exact=True)).to_be_visible()
        expect(pair.get_by_text("MX", exact=False)).to_have_count(0)
        expect(page.get_by_role("form", name=FORM, exact=True)).to_have_count(0)
        expect(page.get_by_text(BLOCKER, exact=False)).to_have_count(0)
        self.assertEqual(stub.technical_reads, [])
        self.capture(page, "selected-pair-desktop")
        for document, label in ((MATERIAL, "BOM origin"), (FIRST, "selected source origin")):
            original = pair.get_by_role("link", name=f"Open the {label} at {SHEET[document]} · {ORIGIN_CELL[document]} (new tab)",
                                        exact=True)
            path, query = urlsplit(original.get_attribute("href")).fragment.split("?")
            self.assertEqual(path, f"/documents/{document}/cell")
            self.assertEqual(parse_qs(query), dict(sheet=[SHEET[document]], range=[ORIGIN_CELL[document]],
                                                  rowKey=[KEYS[document]], projectionVersion=["1"]))
            with page.context.expect_page() as popup:
                original.press("Enter")
            focused = popup.value
            expect(focused.locator(f"[data-reading-cell='{ORIGIN_CELL[document]}']")).to_be_focused()
            expect(focused.get_by_text("Canada" if document == MATERIAL else "China", exact=True)).to_be_visible()
            focused.close()
            expect(pair).to_be_visible()
        self.assertEqual(stub.technical_reads, [MATERIAL, FIRST])
        for assertions in page.locator(".proof-case .case-claims").all():
            assertions.locator("summary").press("Enter")
            expect(assertions.get_by_text("Current reviewed value: MX", exact=True)).to_be_visible()
        expect(page.get_by_role("form", name=FORM, exact=True)).to_have_count(0)
        pair.get_by_role("link", name="See this input’s source options", exact=True).click()
        expect(page).to_have_url(fiche(MATERIAL))
        expect(page.get_by_text("Origin statements conflict.", exact=True)).to_be_visible()
        self.assertEqual(stub.writes, [])

    def test_reader_can_follow_exact_pdf_line_without_exposing_write_controls(self):
        """A PDF source opens its own published fragment and line, not a guessed page sibling."""
        page, stub = self.page("reader", source_pdf=True, mobile=True)
        pair = page.get_by_role("region", name=PAIR, exact=True)
        expect(page.get_by_role("form", name=FORM, exact=True)).to_have_count(0)
        expect(page.get_by_role("button", name="Review:", exact=False)).to_have_count(0)
        self.capture(page, "selected-pair-mobile")
        source = pair.get_by_role("link", name="Open the selected source origin at", exact=False)
        path, query = urlsplit(source.get_attribute("href")).fragment.split("?")
        self.assertEqual(path, f"/documents/{FIRST}/page/2")
        self.assertEqual(parse_qs(query), dict(rowKey=[KEYS[FIRST]], projectionVersion=["1"], fragment=["2"], line=["3"]))
        with page.context.expect_page() as popup:
            source.click()
        citation = popup.value.get_by_role("region", name="Cited location", exact=True)
        expect(citation).to_be_focused()
        expect(citation.get_by_text("SYN-SPACER | China", exact=True)).to_be_visible()
        self.assertEqual(stub.writes, [])

    def test_separate_recorded_reliance_remains_available_without_link_or_renew(self):
        """A stale action list cannot offer linking; an already eligible recorded pin retains its separate action."""
        page, stub = self.page("admin", direct=True, historical=True)
        expect(page.get_by_role("region", name=PAIR, exact=True)).to_be_visible()
        form = page.get_by_role("form", name=FORM, exact=True)
        intent = form.get_by_role("combobox", name="What do you want to record?", exact=True)
        self.assertEqual(intent.get_by_role("option").evaluate_all("items => items.map(i => i.value)"), ["", "rely"])
        expect(intent).to_have_value("")
        intent.select_option("rely")
        form.get_by_role("combobox", name="Field", exact=True).select_option("declaredOrigin")
        choices = form.get_by_role("combobox", name="Decision", exact=True)
        expect(choices.get_by_role("option", name="June statement checked", exact=False)).to_have_count(1)
        expect(choices).to_have_value("")
        expect(form.get_by_role("button", name="Record reliance decision", exact=True)).to_be_disabled()
        self.assertEqual(stub.writes, [])

    def test_missing_original_citation_stays_labelled_in_es_and_fr(self):
        """Use an actual cited row as fallback, not an invented origin, in each additional workspace locale."""
        cases = (
            ("es", "Los originales seleccionados indican orígenes distintos",
             "La cita exacta del valor original no está disponible aquí.", "nueva pestaña"),
            ("fr", "Les originaux sélectionnés indiquent des origines différentes",
             "La citation exacte de la valeur originale n’est pas disponible ici.", "nouvel onglet"),
        )
        for locale, title, unavailable, tab in cases:
            with self.subTest(locale=locale):
                page, stub = self.page("reader", locale=locale, mobile=True, direct=True, missing_value=True)
                pair = page.get_by_role("region", name=title, exact=True)
                expect(pair.get_by_text(unavailable, exact=True)).to_be_visible()
                expect(pair.get_by_text("China", exact=False)).to_have_count(0)
                fallback = pair.get_by_role("link", name=f"Declaration · A5 ({tab})", exact=False)
                expect(fallback).to_be_visible()
                self.assertEqual(page.evaluate("document.documentElement.scrollWidth"), 390)
                self.assertEqual(stub.writes, [])


if __name__ == "__main__":
    unittest.main()
