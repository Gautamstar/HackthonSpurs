"""Exercise source-first business details, native navigation and relationship authority in Chromium on real services."""
import re
import unittest
from urllib.parse import urlencode
from uuid import UUID

from playwright.sync_api import expect
from observation_test_environment import configure, stack, terminal_run, wait_for
from origin_vault_baseline import admit
from origin_vault_directory_cases import (
    BOM, DECLARATION_BOOK, R1, SCAN, authority_counts, exact_row, explicit_confirmed_link, reader_account,
)
from origin_vault_fixtures import originals
from test_document_ui import WorkspaceBrowser


class BusinessFicheBrowser(WorkspaceBrowser):
    profiles = ("--profile", "local-pdf")

    @classmethod
    def setUpClass(cls):
        """Start only the synthetic local stack, publish independently annotated originals, and use a real reader cookie."""
        configure()
        stack.ENV["UPLOAD_MAX_BYTES"] = "262144"
        super().setUpClass()
        cls.admin = stack.DocumentsAPI.cookie
        _, cls.reader = reader_account(cls.admin)
        cls.docs = {name: str(UUID(admit(name, media, data, cls.reader))) for name, (media, data) in originals().items()}
        wait_for(lambda: all(terminal_run(doc) for doc in cls.docs.values()))

    def reader_page(self, mobile=False):
        """Start with a fresh, real, read-only browser session, optionally in a narrow dark viewport."""
        ctx = self.browser.new_context(viewport={"width": 390 if mobile else 1280, "height": 844},
                                       color_scheme="dark" if mobile else "light", locale="en-US")
        self.addCleanup(ctx.close)
        name, value = self.reader.split("=", 1)
        ctx.add_cookies([{"name": name, "value": value, "url": self.url.split("#")[0], "httpOnly": True}])
        return ctx.new_page()

    def test_scopes_rows_paging_and_citations(self):
        """Open both observed revisions without repicking a workbook; return through a physical citation and paged list."""
        page = self.reader_page()
        doc = self.docs[BOM]
        before = authority_counts()
        page.goto(self.url + "/" + doc)
        fiche = page.locator("article.fiche")
        scopes = fiche.get_by_role("link", name=re.compile("Open BOM revision"))
        expect(scopes).to_have_count(2)
        self.assertTrue(all("bomReceiptId=" + doc in link for link in scopes.evaluate_all("els => els.map(e => e.href)")))
        second = scopes.filter(has_text="SYNTH-ROTOR-02")
        second.click()
        expect(page).to_have_url(re.compile(r"productKey=SYNTH-ROTOR-02&revision=R2"))
        page.go_back()
        expect(fiche.get_by_role("heading", name="What we read")).to_be_visible()
        fiche.get_by_text("See physical rows in source order", exact=True).click()
        fiche.get_by_role("link", name="Next rows").click()
        expect(page).to_have_url(re.compile(r"after="))
        page_url = page.url
        row = fiche.locator(".fiche-rows > li > a").first
        row_name = row.inner_text()
        row.click()
        expect(fiche.get_by_role("table")).to_be_visible()
        target = fiche.locator("table a[href*='/cell?']").first
        target_href = target.get_attribute("href")
        target.click()
        expect(page.locator("[data-reading-cell]:focus")).to_be_visible()
        page.get_by_role("link", name="Back to business reading").click()
        expect(fiche.get_by_role("table")).to_be_visible()
        expect(target).to_be_focused()
        self.assertEqual(target.get_attribute("href"), target_href)
        fiche.get_by_role("link", name="Back to document details").click()
        expect(page).to_have_url(page_url)
        expect(fiche.locator(".fiche-rows > li > a").filter(has_text=row_name).first).to_be_focused()
        self.assertEqual(authority_counts(), before)

    def test_recorded_and_possible_links_remain_distinct(self):
        """Observe a suggestion in both sources, make one explicit eligible link via the real admin, then revisit as reader."""
        page = self.reader_page(mobile=True)
        doc = self.docs[DECLARATION_BOOK]
        row = exact_row(self.reader, doc, "Synthetic declaration", 2)
        address = self.url + "/" + doc + "/fiche?" + urlencode(dict(rowKey=row["rowKey"], projectionVersion=1))
        page.goto(address)
        fiche = page.locator("article.fiche")
        expect(fiche.get_by_text("No recorded links for this row.")).to_be_visible()
        expect(fiche.get_by_role("heading", name="Possible matches")).to_be_visible()
        checks = fiche.get_by_text("Compare cited values", exact=True).first
        checks.click()
        expect(fiche.get_by_text("This row", exact=True).first).to_be_visible()
        expect(fiche.get_by_text("Other row", exact=True).first).to_be_visible()
        self.assertTrue(page.evaluate("document.documentElement.scrollWidth <= window.innerWidth"))
        explicit_confirmed_link(self.admin, self.reader, self.docs, lambda: None)
        before = authority_counts()
        page.reload()
        use = fiche.locator(".fiche-relations > ul").first
        expect(use.get_by_text("Currently usable", exact=True)).to_be_visible()
        counterpart = use.get_by_role("link", name=re.compile(r"SYN-FLANGE.*A4"))
        counterpart.click()
        expect(page).to_have_url(re.compile(self.docs[BOM] + r"/fiche\?"))
        expect(fiche.locator(".fiche-relations > ul").first.get_by_text("Currently usable", exact=True)).to_be_visible()
        page.go_back()
        expect(counterpart).to_be_focused()
        self.assertEqual(authority_counts(), before)

    def test_scanned_row_is_not_a_transcript_line(self):
        """Open a visual row citation from the local OCR reading, preserving page, band and pinned source."""
        page = self.reader_page()
        doc = self.docs[SCAN]
        page.goto(self.url + "/" + doc)
        expect(page.get_by_role("heading", name="What we read")).to_be_visible()
        physical = page.get_by_text("See physical rows in source order", exact=True)
        if physical.count():
            physical.click()
        rows = page.locator("article.fiche .fiche-rows")
        citation = rows.get_by_role("link", name=re.compile(r"Page 1.*visual row")).first
        citation.click()
        target = page.locator(".fiche-source-target")
        expect(target).to_be_focused()
        expect(target.get_by_role("heading")).to_contain_text("visual row")
        expect(target.get_by_text(re.compile("not transcript line numbers"))).to_be_visible()
        expect(target.locator("blockquote").first).to_be_visible()


if __name__ == "__main__":
    unittest.main(verbosity=2)
