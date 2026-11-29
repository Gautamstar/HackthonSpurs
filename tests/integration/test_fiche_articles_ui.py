"""Exercise the compiled article results using synthetic HTTP interception without a server."""
import os
from pathlib import Path
import unittest
from urllib.parse import urlencode

from playwright.sync_api import expect, sync_playwright

from fiche_articles_fixture import BASE, CURSOR, DOC, OBS, RESULTS, FicheArticleFixture, InvoiceArticleFixture, item
from proof_case_browser_stub import DIST

FICHE = BASE + f"/#/documents/{DOC}/fiche"
ROW_URL = FICHE + "?" + urlencode(dict(rowKey=item(25)["rowKey"], projectionVersion=1))
PASSPORT_URL = f"#/passports/{DOC}?" + urlencode(dict(rowKey=item(25)["rowKey"], projectionVersion=1))


class FicheArticlesUi(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Use current compiled assets in installed Chromium."""
        assert (DIST / "index.html").is_file(), "Build frontend before running this test."
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))

    def page(self, stub, route=FICHE, *, width=1280, language="en-US", theme="light"):
        """Open a measured viewport in a separate synthetic account context."""
        context = self.browser.new_context(locale=language, viewport=dict(width=width, height=850),
                                           color_scheme=theme, service_workers="block")
        self.addCleanup(context.close)
        context.route("**/*", stub.respond)
        page = context.new_page()
        if isinstance(stub, InvoiceArticleFixture) and route == FICHE:
            with page.expect_response(lambda response: "/api/workspace/evidence/materials?" in response.url):
                page.goto(route)
        else:
            page.goto(route)
        return page

    def capture(self, page, name):
        """Write screenshots only with a caller supplied local evidence location."""
        if dest := os.environ.get("SPURS_ARTICLE_CAPTURE"):
            output = Path(dest)
            output.mkdir(parents=True, exist_ok=True)
            page.screenshot(path=output / (name + ".png"))

    def test_upload_polls_until_the_exact_receipt_has_article_results(self):
        """Keep pending separate, then open the same accepted receipt's results without upload reselection."""
        stub = FicheArticleFixture("admin", pending=True)
        page = self.page(stub, BASE + "/#/documents")
        page.locator("#document-file").set_input_files(dict(name="invented.csv", mimeType="text/csv",
                                                            buffer=b"part,qty\nZ-TAIL-26,12\n"))
        page.get_by_role("button", name="Upload document locally", exact=True).click()
        expect(page).to_have_url(FICHE)
        expect(page.get_by_text("This view updates automatically.", exact=False)).to_be_visible()
        expect(page.get_by_role("table", name="Articles and products read")).to_have_count(0)
        self.assertFalse(any(path == RESULTS for _, path, _ in stub.requests))
        expect(page.get_by_role("table", name="Articles and products read")).to_be_visible(timeout=10000)
        self.assertEqual(sum(path == OBS for _, path, _ in stub.requests), 2)
        self.assertEqual([(method, path) for method, path, _ in stub.requests if method != "GET"], [("POST", "/api/documents")])
        self.assertEqual(sum(path == RESULTS for _, path, _ in stub.requests), 1)

    def test_search_filters_before_pagination_and_keeps_source_actions_and_context(self):
        """Find a second-page code by server search, preserve raw values, and return with focus."""
        stub = FicheArticleFixture("admin")
        page = self.page(stub)
        region = page.get_by_role("region", name="Articles and products read", exact=True)
        link = region.get_by_role("link", name="Z-TAIL-26", exact=True)
        expect(region.get_by_role("row")).to_have_count(26)
        expect(link).to_have_count(0)
        wrong = region.get_by_role("row").filter(has=page.get_by_role("link", name="A-ITEM-00", exact=True))
        expect(wrong.get_by_text("Passport preparation is unavailable for this row")).to_be_visible()
        expect(wrong.get_by_role("link", name="Prepare private passport")).to_have_count(0)
        expect(wrong.get_by_text("Lot: LOT-2026-029", exact=True)).to_have_count(0)
        first_page_reads = [q for method, path, q in stub.requests if path == RESULTS]
        self.assertEqual(first_page_reads, [dict(documentId=[DOC], sort=["newest"], limit=["25"])])
        self.assertEqual(sum(path == OBS for _, path, _ in stub.requests), 1)
        region.get_by_role("button", name="Next page").press("Enter")
        expect(link).to_be_visible()
        expect(region.get_by_text("Page 2", exact=True)).to_be_visible()
        self.assertEqual([q["cursor"] for _, path, q in stub.requests if path == RESULTS and "cursor" in q], [[CURSOR]])

        search = region.get_by_role("searchbox", name="Search")
        search.fill("Z-TAIL-26")
        region.locator('select[name="kind"]').select_option("material")
        region.locator('select[name="status"]').select_option("partial")
        region.locator('select[name="sort"]').select_option("name-desc")
        region.get_by_role("button", name="Apply filters").click()
        expect(region.get_by_role("row")).to_have_count(2)
        self.assertEqual([q for _, path, q in stub.requests if path == RESULTS][-1], dict(
            documentId=[DOC], q=["Z-TAIL-26"], kind=["material"], status=["partial"], sort=["name-desc"], limit=["25"]))
        row = region.get_by_role("row").filter(has=page.get_by_role("link", name="Z-TAIL-26", exact=True))
        for word in ("Fixture spacer", "Invented metal works", "12 · kg", "0 · CAD",
                     "19.5 · Currency not identified", "CA"):
            expect(row.get_by_text(word, exact=True)).to_be_visible()
        expect(row.get_by_role("rowheader").get_by_text("Lot: LOT-2026-029", exact=True)).to_be_visible()
        expect(row.get_by_role("link", name="Invented workbook · A28")).to_have_attribute(
            "href", f"#/documents/{DOC}/cell?" + urlencode(dict(sheet="Invented workbook", range="A28",
                                                               rowKey=item(25)["rowKey"], projectionVersion=1)))
        expect(row.get_by_role("link", name="Prepare private passport")).to_have_attribute("href", PASSPORT_URL)
        expect(region.get_by_role("link", name="See exceptions for this document")).to_have_attribute(
            "href", f"#/exceptions?documentId={DOC}")
        self.capture(page, "desktop-admin-article")
        link.press("Enter")
        expect(page).to_have_url(ROW_URL)
        expect(page.get_by_role("heading", name="Z-TAIL-26", exact=True)).to_be_focused()
        lot_source = page.get_by_role("link", name="Invented workbook · I28", exact=True)
        expect(lot_source).to_have_attribute("href", f"#/documents/{DOC}/cell?" + urlencode(dict(
            sheet="Invented workbook", range="I28", rowKey=item(25)["rowKey"], projectionVersion=1)))
        page.get_by_role("link", name="Back to document details").press("Enter")
        expect(link).to_be_focused()
        expect(search).to_have_value("Z-TAIL-26")
        expect(region.locator('select[name="sort"]')).to_have_value("name-desc")
        expect(region.locator('select[name="status"]')).to_have_value("partial")
        self.assertTrue(all(method == "GET" for method, _, _ in stub.requests))

    def test_reader_localization_and_mismatched_versions_do_not_offer_a_passport(self):
        """Keep the same evidence readable on a narrow screen and reject a different publication."""
        stub = FicheArticleFixture("reader")
        page = self.page(stub, width=390, language="fr-CA", theme="dark")
        region = page.get_by_role("region", name="Articles et produits lus", exact=True)
        row = region.get_by_role("row").filter(has=page.get_by_role("link", name="A-ITEM-01", exact=True))
        expect(row.get_by_text("La préparation privée nécessite un administrateur")).to_be_visible()
        expect(region.locator("a[href^='#/passports/']")).to_have_count(0)
        self.assertTrue(page.evaluate("document.documentElement.scrollWidth <= window.innerWidth"))
        self.capture(page, "mobile-reader-fr")
        region.get_by_role("table").scroll_into_view_if_needed()
        self.capture(page, "mobile-reader-fr-table")
        changed = self.page(FicheArticleFixture("admin", changed=True), width=390)
        expect(changed.get_by_role("alert")).to_contain_text("publication changed")
        expect(changed.get_by_role("link", name="Prepare private passport")).to_have_count(0)
        expect(changed.get_by_role("table", name="Articles and products read")).to_have_count(0)



    def test_invoice_title_and_first_business_row_use_one_bounded_typed_material(self):
        """Identify the invoice from its own located values, not a transcript label or provider state."""
        stub = InvoiceArticleFixture()
        page = self.page(stub)
        expect(page.get_by_role("heading", name="Supplier invoice · INV-FX-029", exact=True)).to_be_visible()
        invoice_source = page.locator(".fiche-heading").get_by_role("link", name="Page 1 · fragment 1 · transcript line 3")
        expect(invoice_source).to_have_attribute("href", f"#/documents/{DOC}/page/1?" + urlencode(dict(
            rowKey="page/1/1/8//invoice-item", projectionVersion=1, fragment=1, line=3)))
        table = page.get_by_role("table", name="Articles and products read")
        first = table.get_by_role("row").nth(1)
        expect(first.get_by_role("link", name="PART-294", exact=True)).to_be_visible()
        expect(first.get_by_text("CAD 25.00", exact=True)).to_be_visible()
        expect(first.get_by_text("CAD 25.00 · CAD", exact=True)).to_have_count(0)
        expect(table.get_by_role("row")).to_have_count(20)
        page.locator('select[name="sort"]').select_option("name-desc")
        page.get_by_role("button", name="Apply filters").click()
        expect(table.get_by_role("row").nth(1).get_by_role("link", name="RAW 1", exact=True)).to_be_visible()
        self.assertEqual(sum(path == "/api/workspace/evidence/materials" for _, path, _ in stub.requests), 1)

    def test_invoice_identity_fails_closed_for_duplicates_stale_or_non_exhaustive_materials(self):
        """Keep the existing generic heading and order when material identity is not unique and current."""
        for mismatch in ("duplicate", "stale", "cursor"):
            with self.subTest(mismatch=mismatch):
                stub = InvoiceArticleFixture(mismatch)
                page = self.page(stub)
                table = page.get_by_role("table", name="Articles and products read")
                expect(table.get_by_role("row")).to_have_count(20)
                expect(page.get_by_role("heading", name="Untitled image/png document", exact=True)).to_be_visible()
                expect(page.get_by_role("heading", name="Supplier invoice · INV-FX-029", exact=True)).to_have_count(0)
                expect(table.get_by_role("row").nth(1).get_by_role("link", name="RAW 1", exact=True)).to_be_visible()


    def test_invoice_ready_is_distinct_from_actionable_partial_reading(self):
        """Use available server state without requesting attention for retained OCR diagnostics."""
        for outcome in ("available", "partial"):
            with self.subTest(outcome=outcome):
                ready = outcome == "available"
                stub = InvoiceArticleFixture(outcome=outcome, ocr_notes=True)
                page = self.page(stub, BASE + "/#/documents")
                doc = page.get_by_role("main").get_by_role("link", name="Untitled PNG document", exact=True)
                row = doc.locator("xpath=ancestor::tr")
                expect(row.get_by_role("link", name="Needs attention", exact=True)).to_have_count(0 if ready else 1)
                if ready:
                    expect(row.get_by_text("Processing complete · provisional", exact=True)).to_be_visible()
                    row.get_by_text("OCR reading notes", exact=True).click()
                    expect(row.get_by_text("Some text could not be assigned to a row.", exact=True)).to_be_visible()
                else:
                    expect(row.get_by_text("Some fields are missing.", exact=True)).to_be_visible()
                doc.click()
                header = page.locator(".fiche-heading")
                expect(header.get_by_role("heading", name="Supplier invoice · INV-FX-029", exact=True)).to_be_visible()
                expect(header.get_by_role("heading", name="What needs checking", exact=True)).to_have_count(0 if ready else 1)
                expect(header.get_by_text("Processing complete · provisional", exact=True)).to_have_count(1 if ready else 0)
                if ready:
                    header.get_by_text("OCR reading notes", exact=True).click()
                    expect(header.get_by_text("Text could not be assigned to an item.", exact=True)).to_be_visible()
                material = page.get_by_role("table", name="Articles and products read").get_by_role("row").nth(1)
                expect(material.get_by_role("link", name="PART-294", exact=True)).to_be_visible()
                expect(material.get_by_role("link", name="Prepare private passport")).to_have_count(0)
                self.capture(page, "invoice-" + outcome)

if __name__ == "__main__":
    unittest.main()
