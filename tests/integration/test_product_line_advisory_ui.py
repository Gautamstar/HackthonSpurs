"""Verify the optional product-line advisory with purely synthetic browser traffic."""
import os
import unittest
from urllib.parse import urlsplit

from playwright.sync_api import expect, sync_playwright

from proof_case_browser_stub import BASE, CREATED, DIST, LINE
from test_merged_workspace_ui import AUDIT, MergedWorkspaceFixture


PRODUCT = "SYNTH-PRODUCT-45"
PART = "SYNTH-PART-21"
LINE_PATH = f"/api/product-lines/{LINE}"
LINE_HREF = BASE + f"/#/products/line/{LINE}"


class ProductAdvisoryFixture(MergedWorkspaceFixture):
    """Serve a single durable product line; leave authorization and audit recording to the parent fixture."""

    def respond(self, route):
        """Return the synthetic line regardless of account role without any server or provider."""
        request = route.request
        url = urlsplit(request.url)
        if request.method == "GET" and url.netloc == urlsplit(BASE).netloc and url.path == LINE_PATH:
            line = dict(id=LINE, identity=dict(productId=PRODUCT, lineId="7", partId=PART),
                        basis="manual", values=[], source=None, reason="Independent fixture", createdAt=CREATED)
            return route.fulfill(json=dict(line=line, baselineActive=True, links=[], comparisons=[]))
        return super().respond(route)


class ProductAdvisoryBrowser(unittest.TestCase):
    def test_administrator_sees_an_optional_question_and_reader_cannot_submit(self):
        """Do not assert origin or send an advisory request just by viewing the product line."""
        assert (DIST / "index.html").is_file(), "Build the integration branch first."
        with sync_playwright() as driver:
            browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
            for role in ("admin", "reader"):
                with self.subTest(role=role):
                    fixture = ProductAdvisoryFixture(role)
                    context = browser.new_context(locale="en-US", service_workers="block")
                    try:
                        page = context.new_page()
                        context.route("**/*", fixture.respond)
                        page.goto(LINE_HREF)
                        expect(page.get_by_role("heading", name=f"{PRODUCT} · 7 · {PART}")).to_be_visible()
                        claim = page.get_by_role("textbox", name="Claim", exact=True)
                        submit = page.get_by_role("button", name="Run audit", exact=True)
                        self.assertEqual(fixture.writes, [])
                        if role == "reader":
                            expect(claim).to_have_count(0)
                            expect(submit).to_have_count(0)
                            continue
                        expect(claim).to_be_visible()
                        question = claim.input_value()
                        self.assertIn(PRODUCT, question)
                        self.assertIn(PART, question)
                        self.assertTrue(question.rstrip().endswith("?"), question)
                        consent = page.locator("#audit-transfer-notice")
                        expect(consent).to_contain_text("Only submit text you are authorized to share.")
                        expect(submit).to_have_accessible_description(consent.inner_text())
                        claim.focus()
                        self.assertEqual(fixture.writes, [])
                        submit.press("Enter")
                        expect(page.get_by_text("The audit agent is not enabled in this workspace.")).to_be_visible()
                        self.assertEqual([(method, path, body["claim"]) for method, path, body in fixture.writes],
                                         [("POST", AUDIT, question)])
                    finally:
                        context.close()
            browser.close()
