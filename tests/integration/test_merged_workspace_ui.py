"""Test merged workspace guidance and page-exact evidence using invented browser responses."""
import os
import unittest
from urllib.parse import urlencode, urlsplit

from playwright.sync_api import expect, sync_playwright

from proof_case_browser_stub import BASE, CREATED, DIST, MATERIAL, CaseBrowserStub


DOCUMENTS = BASE + "/#/documents"
TECHNICAL = f"/api/documents/{MATERIAL}"
TITLE = "Invented indexed certificate"
QUOTE = "Synthetic spacer origin Canada"
FIRST_ONLY = "Invoice 772 applies to no other page"
HINT = "Include this document in your browser’s checks"
AUDIT = "/api/audit/suggest"
GUIDE = "Start here"


class MergedWorkspaceFixture(CaseBrowserStub):
    """Serve two independent pages and record every non-read request without remote transport."""

    def __init__(self, role="admin"):
        """Start with no externally visible state and no written records."""
        super().__init__(role)
        self.writes = []

    def respond(self, route):
        """Provide only the invented document and readbacks for the exact fixture account."""
        request = route.request
        url = urlsplit(request.url)
        if url.netloc != urlsplit(BASE).netloc:
            return route.abort()
        if request.method != "GET":
            self.writes.append((request.method, url.path, request.post_data_json
                                if request.header_value("content-type") == "application/json" else None))
            if url.path == AUDIT and request.method == "POST" and self.role == "admin":
                return route.fulfill(status=503, json=dict(code="audit_chat_not_configured", status=503))
            return route.fulfill(status=403, json=dict(code="unexpected_fixture_write", status=403))
        if url.path == "/api/workspace/evidence/documents":
            item = dict(id=MATERIAL, documentId=MATERIAL, projectionVersion=1, kind="document", label=TITLE,
                        locator=None, createdAt=CREATED, mediaType="application/pdf", readingState="Completed",
                        status="available", scopeCount=0, issues=[], fields=[])
            return route.fulfill(json=dict(items=[item], nextCursor=None))
        if url.path == "/api/search/stats":
            return route.fulfill(json=dict(embeddingsConfigured=True, visionOcrConfigured=True,
                auditConfigured=True, auditChatConfigured=True, indexedDocuments=1, totalDocuments=1, totalChunks=2,
                model="invented", visionModel="invented"))
        if url.path == TECHNICAL:
            return route.fulfill(json=dict(id=MATERIAL, state="Completed", attempt=1, mediaType="application/pdf"))
        if url.path == TECHNICAL + "/result":
            texts = (f"{QUOTE}\n{FIRST_ONLY}", f"other lines\n{QUOTE}\npage two's next line")
            return route.fulfill(json=dict(documentId=MATERIAL, version=1, readerVersion="spur/2:synthetic",
                fragments=[dict(locator=dict(kind="page", page=i), text=body, method="ocr")
                           for i, body in enumerate(texts, start=1)], warnings=[]))
        if url.path == TECHNICAL + "/index-status":
            return route.fulfill(json=dict(documentId=MATERIAL, state="Queued", chunkCount=0))
        return super().respond(route)


class MergedWorkspaceBrowser(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Run tests against the production HTTP build, not a previous application server."""
        assert (DIST / "index.html").is_file(), "Build the integration branch in frontend/dist first."
        browser_driver = sync_playwright().start()
        cls.addClassCleanup(browser_driver.stop)
        cls.browser = browser_driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def open(self, path=DOCUMENTS, *, role="admin", touch=False):
        """Open the route at a desktop or touch viewport with all requests intercepted by Python."""
        fixture = MergedWorkspaceFixture(role)
        viewport = {"width": 390, "height": 844} if touch else {"width": 1440, "height": 900}
        context = self.browser.new_context(locale="en-US", viewport=viewport, has_touch=touch,
                                           is_mobile=touch, reduced_motion="reduce", service_workers="block")
        self.addCleanup(context.close)
        context.route("**/*", fixture.respond)
        page = context.new_page()
        page.goto(path)
        return page, fixture

    def assert_tip_fits(self, tip, width):
        """Check that the readable help panel fits within the viewport even from the rightmost column."""
        position = tip.bounding_box()
        self.assertIsNotNone(position)
        self.assertGreaterEqual(position["x"], 0)
        self.assertLessEqual(position["x"] + position["width"], width)

    def test_mouse_and_keyboard_help_do_not_change_the_personal_list(self):
        """Hover and Escape, then Tab into accessible help without submitting or changing selection."""
        page, fixture = self.open()
        row = page.get_by_role("row").filter(has_text=TITLE)
        toggle = row.get_by_role("button", name="Add to my list")
        trigger = row.locator("button.local-checks-help")
        tip = page.get_by_role("tooltip")
        expect(toggle).to_be_visible()
        expect(trigger).to_have_accessible_name("About browser checks")
        trigger.hover()
        expect(tip).to_contain_text(HINT)
        self.assert_tip_fits(tip, 1440)
        page.keyboard.press("Escape")
        expect(tip).to_have_count(0)
        toggle.focus()
        page.keyboard.press("Tab")
        expect(trigger).to_be_focused()
        expect(trigger).to_have_accessible_description(tip.inner_text())
        page.keyboard.press("Escape")
        expect(trigger).to_be_focused()
        expect(tip).to_have_count(0)
        expect(toggle).to_be_visible()
        self.assertEqual(fixture.writes, [])

    def test_touch_help_toggles_and_removing_final_personal_check_survives_reload(self):
        """Tap help, dismiss it, then add and remove the single local selection without document deletion."""
        page, fixture = self.open(touch=True)
        row = page.get_by_role("row").filter(has_text=TITLE)
        trigger = row.locator("button.local-checks-help")
        tip = page.get_by_role("tooltip")
        trigger.tap()
        expect(tip).to_be_visible()
        self.assert_tip_fits(tip, 390)
        trigger.tap()
        expect(tip).to_have_count(0)
        row.get_by_role("button", name="Add to my list").tap()
        expect(row.get_by_role("button", name="Remove from my list")).to_be_visible()
        page.reload()
        row.get_by_role("button", name="Remove from my list").tap()
        page.goto(f"{DOCUMENTS}/{MATERIAL}/reading")
        expect(page.locator("#reading-page-1")).to_contain_text(QUOTE)
        page.goto(DOCUMENTS)
        expect(row.get_by_role("button", name="Add to my list")).to_be_visible()
        expect(row.get_by_role("link", name=TITLE)).to_be_visible()
        self.assertEqual(fixture.writes, [])

    def test_quote_does_not_jump_to_another_page_and_index_progress_is_indeterminate(self):
        """Request the second cited page despite the same quote or an unmatched value on page one."""
        for query, matches in ((QUOTE, True), (FIRST_ONLY, False)):
            with self.subTest(query=query):
                href = f"{DOCUMENTS}/{MATERIAL}/page/2?" + urlencode(dict(quote=query))
                page, fixture = self.open(href, role="reader")
                bar = page.get_by_role("progressbar", name="Indexing progress")
                expect(bar).to_be_visible()
                self.assertIsNone(bar.get_attribute("aria-valuenow"))
                first = page.locator("#reading-page-1")
                second = page.locator("#reading-page-2")
                expect(first).to_contain_text(FIRST_ONLY)
                expect(second).to_contain_text(QUOTE)
                expect(first.locator("mark")).to_have_count(0)
                if matches:
                    expect(second.locator("mark")).to_have_text(QUOTE)
                    page.get_by_role("button", name="Show in the transcript").press("Enter")
                    expect(second).to_be_focused()
                else:
                    expect(second.locator("mark")).to_have_count(0)
                    expect(page.get_by_text("These words were not found in this reading.", exact=False)).to_be_visible()
                    expect(page.get_by_role("button", name="Show in the transcript")).to_have_count(0)
                self.assertEqual(fixture.writes, [])

    def test_start_guide_is_optional_and_respects_role(self):
        """Keep onboarding closed initially and point to existing destinations only."""
        for role, upload in (("admin", True), ("reader", False)):
            with self.subTest(role=role):
                page, fixture = self.open(BASE + "/#/workspace", role=role)
                guide = page.locator("details.start")
                expect(guide.locator("summary")).to_have_text(GUIDE)
                expect(guide.locator("a").first).to_be_hidden()
                guide.locator("summary").press("Enter")
                expect(guide.locator("a").first).to_be_visible()
                href = "#/documents?upload=1" if upload else "#/documents"
                expect(guide.locator("a").first).to_have_attribute("href", href)
                expect(guide.locator("a[href='#/exceptions']")).to_be_visible()
                expect(guide.locator("a[href='#/passports']")).to_have_count(int(upload))
                self.assertEqual(fixture.writes, [])

    def test_advisory_requires_an_explicit_admin_action_and_reports_unconfigured(self):
        """Do not run an external advisory request for navigation, draft input or reader interaction."""
        for role in ("admin", "reader"):
            with self.subTest(role=role):
                page, fixture = self.open(role=role)
                page.get_by_text("Search and indexing tools", exact=True).press("Enter")
                expect(page.locator("details.hybrid-tools")).to_have_attribute("open", "")
                author = page.get_by_role("textbox", name="Claim", exact=True)
                if role == "reader":
                    expect(author).to_have_count(0)
                    self.assertEqual(fixture.writes, [])
                    continue
                submit = page.get_by_role("button", name="Run audit")
                expect(submit).to_be_disabled()
                expect(submit).to_have_accessible_description(page.locator("#audit-transfer-notice").inner_text())
                author.fill("An invented claim about evidence")
                expect(submit).to_be_enabled()
                self.assertEqual(fixture.writes, [])
                submit.press("Enter")
                expect(page.get_by_text("The audit agent is not enabled in this workspace.")).to_be_visible()
                self.assertEqual(len(fixture.writes), 1)
                method, path, body = fixture.writes[0]
                self.assertEqual((method, path, body["claim"]), ("POST", AUDIT, "An invented claim about evidence"))
