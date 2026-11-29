"""Validate private per-upload passport routing and rejection of out-of-scope rows in the compiled interface."""
import os
import unittest
from urllib.parse import parse_qs, urlsplit
from playwright.sync_api import expect, sync_playwright
from fiche_articles_fixture import BASE, DOC, InvoiceArticleFixture


class ReceiptPassportFixture(InvoiceArticleFixture):
    """Serve one receipt and simulate an empty result, wrong document, or stale projection independently."""

    def respond(self, route):
        """Enforce the receipt scope for the passport material page before returning a synthetic result."""
        url = urlsplit(route.request.url)
        if url.path.endswith("/evidence/materials") and parse_qs(url.query).get("limit") == ["25"]:
            assert parse_qs(url.query) == dict(documentId=[DOC], sort=["newest"], limit=["25"])
            _, typed = self.invoice_rows()
            if self.mismatch == "foreign":
                typed["documentId"] = "99999999-9999-4999-8999-999999999999"
            if self.mismatch == "stale":
                typed["projectionVersion"] = 99
            return route.fulfill(json=dict(items=[] if self.mismatch == "empty" else [typed], nextCursor=None))
        return super().respond(route)


class ReceiptPassportUi(unittest.TestCase):
    """Check a private receipt link, its internal QR and failure modes, without external services."""

    def test_passport_scope(self):
        """Check evidence, private link, no QR for empty results and no display for stale or foreign data."""
        with sync_playwright() as pw:
            browser = pw.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
            for mode in (None, "empty", "foreign", "stale", "reader"):
                with self.subTest(mode=mode):
                    context = browser.new_context(locale="en-US")
                    stub = ReceiptPassportFixture(mode)
                    stub.role = "reader" if mode == "reader" else "admin"
                    context.route("**/*", stub.respond)
                    page = context.new_page()
                    path = f"#/passports/{DOC}"
                    page.goto(BASE + "/" + path)
                    if mode == "reader":
                        expect(page.get_by_role("alert")).to_contain_text("requires an administrator")
                    elif mode in ("stale", "foreign"):
                        expect(page.get_by_role("alert")).to_be_visible()
                    elif mode == "empty":
                        expect(page.get_by_text("No cited materials on this page.", exact=False)).to_be_visible()
                    else:
                        expect(page.get_by_role("heading", name="PART-294")).to_be_visible()
                        expect(page.get_by_role("table")).to_contain_text("CAD 25.00")
                        qr = page.locator("[data-private-passport-qr]")
                        qr.locator("summary").click()
                        expect(qr.locator("svg")).to_be_visible()
                        expect(qr.get_by_role("link")).to_have_attribute("href", BASE + "/" + path)
                    if mode:
                        expect(page.locator("[data-private-passport-qr]")).to_have_count(0)
                        expect(page.get_by_role("heading", name="PART-294")).to_have_count(0)
                    context.close()
            browser.close()
