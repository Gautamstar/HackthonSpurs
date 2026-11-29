"""Exercise the operator's table of uploaded documents without exposing any real documents or accounts."""
import os
import unittest
from urllib.parse import urlsplit
from playwright.sync_api import expect, sync_playwright
from fiche_articles_fixture import BASE, DOC, item
from proof_case_browser_stub import CaseBrowserStub, CREATED

EMPTY = "10000000-0000-4000-8000-000000000078"
UNREAD = "10000000-0000-4000-8000-000000000079"


class IndexStub(CaseBrowserStub):
    """Provide equal read outcomes for documents with and without evidence for a passport."""

    def __init__(self, cursor):
        """Use cursor to distinguish incomplete from exhaustive evidence coverage."""
        super().__init__("admin")
        self.cursor = cursor
        self.material_reads = 0

    def respond(self, route):
        """Return private synthetic documents and a single bounded material witness."""
        path = urlsplit(route.request.url).path
        if path == "/api/workspace/evidence/documents":
            rows = [dict(id=doc, documentId=doc, projectionVersion=1, rowKey=None, kind="document",
                         label=label, readingState="Completed", mediaType="application/pdf", fields=[],
                         status=status, scopeKey=None, scopeCount=0, issues=[], createdAt=CREATED, locator=None)
                    for doc, label, status in [(DOC, "Cited fixture", "available"), (EMPTY, "Unseen fixture", "available"),
                                               (UNREAD, "Unclassified fixture", "unclassified")]]
            return route.fulfill(json=dict(items=rows, nextCursor=None))
        if path == "/api/workspace/evidence/materials":
            self.material_reads += 1
            return route.fulfill(json=dict(items=[item(1)], nextCursor=self.cursor))
        return super().respond(route)


class PassportUploadIndexUi(unittest.TestCase):
    """Check keyboard destinations and passport-vs-reading status for completed and unclassified uploads."""

    def test_separate_status_and_action(self):
        """Never promote a reading to a passport when material coverage is missing or incomplete."""
        with sync_playwright() as pw:
            browser = pw.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
            for cursor in (None, "a" * 87):
                with self.subTest(partial=bool(cursor)):
                    stub = IndexStub(cursor)
                    context = browser.new_context(locale="en-US", viewport={"width": 390, "height": 844})
                    context.route("**/*", stub.respond)
                    page = context.new_page()
                    page.goto(BASE + "/#/passports")
                    table = page.get_by_role("table")
                    for column in ("Passport status", "Action"):
                        expect(table.get_by_role("columnheader", name=column, exact=True)).to_be_visible()
                    hit = table.get_by_role("row").filter(has_text="Cited fixture")
                    expect(hit).to_contain_text("Private draft")
                    expect(hit.locator(f'a[href="#/passports/{DOC}"]')).to_be_visible()
                    missing = table.get_by_role("row").filter(has_text="Unseen fixture")
                    expect(missing).to_contain_text("Not checked" if cursor else "No cited materials")
                    wrong = table.get_by_role("row").filter(has_text="Unclassified fixture")
                    expect(wrong.locator(f'a[href="#/passports/{UNREAD}"]')).to_have_count(0)
                    expect(wrong.get_by_role("link", name="Review document", exact=False)).to_have_attribute(
                        "href", f"#/documents/{UNREAD}/fiche")
                    self.assertEqual(stub.material_reads, 1)
                    self.assertTrue(page.evaluate("document.documentElement.scrollWidth <= innerWidth + 1"))
                    context.close()
            browser.close()
