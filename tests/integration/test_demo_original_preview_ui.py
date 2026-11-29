"""Check source-gated image/PDF previews from compiled assets and invented bytes only."""
import os
import unittest
from urllib.parse import urlsplit

from playwright.sync_api import expect, sync_playwright
from fiche_articles_fixture import BASE, CREATED, DOC, OBS, FicheArticleFixture
from printed_fixtures import pdf


class OriginalPreviewBrowser(unittest.TestCase):
    """Exercise the real component when a browser cannot draw a native PDF."""

    def test_pdf_source_text_zoom_and_wrong_signature(self):
        """Load private bytes on demand; show real page text, a zoom control and no mismatched image."""
        stub = FicheArticleFixture("admin")
        originals = []
        media = ["application/pdf"]
        marker = "Invented page for readback"
        content = pdf(1, [[marker]])

        def respond(route):
            """Supply exactly one synthetic source, its publication and its physical page text."""
            path = urlsplit(route.request.url).path
            if path == OBS:
                return route.fulfill(json=dict(documentId=DOC, mediaType=media[0], originalDownloadAllowed=True,
                    readingState="Completed", status="unclassified", projectionVersion=1, items=[], issues=[],
                    rowCount=0, fieldCount=0, nextCursor=None, createdAt=CREATED))
            if path == f"/api/documents/{DOC}/original":
                originals.append(path)
                return route.fulfill(content_type=media[0], body=content)
            if path == f"/api/documents/{DOC}/result":
                return route.fulfill(json=dict(documentId=DOC, fragments=[
                    dict(locator=dict(kind="page", page=1), method="native", text=marker)]))
            return stub.respond(route)

        with sync_playwright() as driver:
            browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
            page = browser.new_page(locale="en-US")
            page.route("**/*", respond)
            page.goto(BASE + f"/#/documents/{DOC}/fiche")
            trigger = page.locator(".original-preview summary").first
            expect(trigger).to_be_visible()
            self.assertFalse(originals)
            trigger.click()
            source = page.locator(".original-preview__text")
            expect(source).to_contain_text(marker)
            page.locator(".original-preview select").first.select_option("150")
            self.assertEqual(source.locator("div").evaluate("e=>e.style.fontSize"), "1.5rem")
            expect(source.locator("a")).to_have_attribute("href", f"#/documents/{DOC}/page/1")
            media[0] = "image/png"
            page.reload()
            trigger.click()
            expect(page.locator(".original-preview")).to_contain_text("Preview unavailable")
            expect(page.locator(".original-preview img")).to_have_count(0)
            self.assertEqual(len(originals), 2)
            browser.close()
