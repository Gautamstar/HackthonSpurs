"""Verify the invoice-first catalog never merges uploads or presents a free-text hit as an invoice."""
import os
import unittest
from urllib.parse import parse_qs, urlsplit

from playwright.sync_api import expect, sync_playwright
from fiche_articles_fixture import BASE, CURSOR, DOC, InvoiceArticleFixture
from proof_case_browser_stub import FIRST


class InvoiceCatalogFixture(InvoiceArticleFixture):
    """Provide separate read-only invoice rows and a product revision from another document."""

    def respond(self, route):
        """Route typed catalogs by their actual read parameters; leave app shell reads to the shared fixture."""
        url = urlsplit(route.request.url)
        query = parse_qs(url.query)
        _, invoice = self.invoice_rows()
        second = invoice | dict(id="e"*64, documentId=FIRST, mediaType="application/pdf")
        other = invoice | dict(id="f"*64, label="Not an invoice", fields=invoice["fields"][1:])
        if url.path.endswith("/evidence/materials"):
            assert route.request.method == "GET"
            assert query["q"] in (["supplier_invoice"], ["PART-294"])
            more = query["q"] == ["PART-294"] and "cursor" not in query
            rows = [other] if more else [invoice, second, other]
            if "documentId" in query:
                rows = [row for row in rows if row["documentId"] in query["documentId"]]
            return route.fulfill(json=dict(items=rows, nextCursor=CURSOR if more else None))
        if url.path.endswith("/evidence/products"):
            assert route.request.method == "GET"
            return route.fulfill(json=dict(items=[other | dict(label="Fixture assembly", kind="product_revision")], nextCursor=None))
        return super().respond(route)


class InvoiceCatalogTabsUi(unittest.TestCase):
    """Exercise real tab URLs, search pagination and source links without uploading any file."""

    def test_upload_identity_tabs_and_scoped_return(self):
        """Keep both receipt links, hide non-invoice text matches, and preserve scoped revision and tab URLs."""
        with sync_playwright() as pw:
            browser = pw.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
            page = browser.new_page(locale="en-US")
            page.route("**/*", InvoiceCatalogFixture().respond)
            page.goto(BASE+"/#/products")
            articles = page.get_by_role("table", name="Invoice articles")
            rows = articles.get_by_role("row").filter(has_text="PART-294")
            expect(rows).to_have_count(2)
            expect(articles).not_to_contain_text("Not an invoice")
            for receipt, fmt in [(DOC, "PNG"), (FIRST, "PDF")]:
                link = rows.get_by_role("link", name=f"INV-FX-029 · {fmt} · {receipt[:8]}")
                expect(link).to_have_attribute("href", f"#/documents/{receipt}/fiche")
            page.get_by_role("searchbox").fill("PART-294")
            page.get_by_role("button", name="Apply filters").click()
            expect(page.get_by_text("No invoice articles on this page.", exact=False)).to_be_visible()
            page.get_by_role("button", name="Next page").click()
            expect(rows).to_have_count(2)
            page.get_by_role("link", name="Products and revisions", exact=True).click()
            expect(page.locator("main table")).to_contain_text("Fixture assembly")
            expect(page.locator("main table")).not_to_contain_text("PART-294")
            page.go_back()
            expect(rows).to_have_count(2)
            expect(page.get_by_role("searchbox")).to_have_value("PART-294")
            page.goto(BASE+f"/#/products?documentId={FIRST}")
            expect(rows).to_have_count(1)
            page.get_by_role("link", name="Products and revisions", exact=True).click()
            expect(page).to_have_url(BASE+f"/#/products/revisions?documentId={FIRST}")
            page.reload()
            expect(page.get_by_role("link", name="Products and revisions", exact=True)).to_have_attribute("aria-current", "page")
            page.get_by_role("link", name="Invoice articles", exact=True).click()
            expect(rows).to_have_count(1)
            browser.close()
