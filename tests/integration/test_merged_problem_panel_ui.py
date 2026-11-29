"""Check the integrated Needs attention route with isolated document-scoped synthetic rows."""
import os
import unittest
from urllib.parse import parse_qs, urlsplit

from playwright.sync_api import expect, sync_playwright

from proof_case_browser_stub import BASE, CREATED, MATERIAL
from test_merged_workspace_ui import MergedWorkspaceFixture


ISSUE = "missing_fields"
ROW = "page/2/1/7"
FIXTURE_LABEL = "Synthetic missing origin"


class AttentionFixture(MergedWorkspaceFixture):
    """Serve a completed partial result and a typed issue only within its exact document scope."""

    def respond(self, route):
        """Leave all authorization and page reads in the shared fixture except two scoped endpoints."""
        request = route.request
        url = urlsplit(request.url)
        if request.method != "GET" or url.netloc != urlsplit(BASE).netloc:
            return super().respond(route)
        if url.path == "/api/workspace/evidence/exceptions":
            scope = parse_qs(url.query)
            issues = [ISSUE, "unattributed_text"]
            item = dict(id="one", label=FIXTURE_LABEL, kind="material", status="partial",
                        readingState="Completed", mediaType="application/pdf", documentId=MATERIAL, rowKey=ROW,
                        projectionVersion=1, createdAt=CREATED, scopeCount=1, issues=issues, fields=[],
                        locator=dict(kind="page", page=2, fragment=1, line=7))
            scoped = scope.get("documentId") == [MATERIAL]
            return route.fulfill(json=dict(items=[item] if scoped else [], nextCursor=None))
        return super().respond(route)


class MergedAttentionBrowser(unittest.TestCase):
    def test_exact_source_and_actionable_issue_stay_visible_with_touch_layout(self):
        """On desktop and touch, preserve the issue's exact row and disclose only incidental OCR notes."""
        with sync_playwright() as driver:
            browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
            for width in (390, 1440):
                with self.subTest(width=width):
                    fixture = AttentionFixture("reader")
                    context = browser.new_context(locale="en-US", viewport=dict(width=width, height=900),
                                                  has_touch=width < 600, service_workers="block")
                    context.route("**/*", fixture.respond)
                    page = context.new_page()
                    page.goto(f"{BASE}/#/exceptions?documentId={MATERIAL}")
                    row = page.get_by_role("row").filter(has_text=FIXTURE_LABEL)
                    expect(page.get_by_role("heading", name="Exceptions")).to_be_visible()
                    expect(page.get_by_text("Filtered to this document")).to_be_visible()
                    expect(row.get_by_text("Some fields are missing.", exact=True)).to_be_visible()
                    notes = row.get_by_text("OCR reading notes", exact=True)
                    expect(notes).to_be_visible()
                    detail = row.get_by_text("Some text could not be assigned to a row.", exact=True)
                    expect(detail).to_be_hidden()
                    if width < 600:
                        notes.tap()
                    else:
                        notes.press("Enter")
                    expect(detail).to_be_visible()
                    follow = row.get_by_role("link", name="Inspect the finding")
                    locator = row.get_by_role("link", name="Open page 2")
                    self.assertEqual(parse_qs(urlsplit(follow.get_attribute("href")).fragment.split("?", 1)[1]),
                                     dict(rowKey=[ROW], projectionVersion=["1"], issue=[ISSUE]))
                    self.assertTrue(locator.get_attribute("href").startswith(f"#/documents/{MATERIAL}/page/2?"))
                    self.assertTrue(page.evaluate("() => document.documentElement.scrollWidth === innerWidth"))
                    self.assertEqual(fixture.writes, [])
                    context.close()
            browser.close()
