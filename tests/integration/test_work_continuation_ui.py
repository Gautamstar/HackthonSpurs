"""Verify the exact secure continuation journey through a real isolated browser and workspace."""
import os
import unittest
from urllib.parse import parse_qs, urlsplit

from playwright.sync_api import expect, sync_playwright

from origin_vault_fixtures import PRODUCT, XLSX, ambiguous_book, clean_bom
from product_proof_fixture import login, workspace
from test_workspace_business_directory import publish
from work_continuation_ui_fixture import CONTINUATION, account, continuation_response, current_row, operation
from work_continuation_ui_fixture import review_target, row_address, session_for, sign_in
from workspace_client import api_json


class WorkContinuationUi(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start the fixture web/API/worker and publish invented original books into the private workspace."""
        cls.base, _ = workspace(cls.addClassCleanup)
        cls.bootstrap = login(cls.base)
        cls.bom = publish(cls.base, cls.bootstrap, "work-resume-bom.xlsx", XLSX, clean_bom())
        cls.partial = publish(cls.base, cls.bootstrap, "work-resume-partial.xlsx", XLSX, ambiguous_book())
        cls.exception_row, detail = current_row(cls.base, cls.bootstrap, cls.partial, "Nomenclature", 4)
        assert detail["label"] == "SYN-PIN" and "missing_fields" in detail["issues"]
        cls.exception = cls.exception_row | dict(kind="exception", issueCode="missing_fields")
        cls.material, _ = current_row(cls.base, cls.bootstrap, cls.bom, PRODUCT, 4)
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def view(self, credentials, path="/", **options):
        """Create a new empty browser context and submit the intended synthetic identity through the form."""
        context = self.browser.new_context(locale="en-US", **options)
        self.addCleanup(context.close)
        page = context.new_page()
        sign_in(page, self.base + path, credentials)
        return page

    def head(self, page):
        """Read the safe account head with this real browser session and assert private cache policy."""
        response = page.request.get(self.base + CONTINUATION)
        self.assertEqual((response.status, response.headers.get("cache-control")), (200, "no-store"))
        return response.json()

    def post_as(self, cookie, version, target):
        """Write a deliberate isolated fixture pointer using a separate session when required by a test."""
        status, _, _ = api_json(self.base, CONTINUATION, operation(version, target), cookie)
        self.assertEqual(status, 200)

    def test_fresh_resume_exact_exception_and_account_isolation(self):
        """Save a real row issue, take a detour, and resume it by keyboard in a new browser."""
        owner = account(self.base, self.bootstrap)
        first = self.view(owner)
        nav = first.get_by_role("navigation", name="Main", exact=True)
        nav.get_by_role("link", name="Exceptions", exact=True).click()
        matches = first.get_by_role("table", name="Exceptions").get_by_role("row").filter(has_text="Nomenclature")
        matches.get_by_role("link", name="SYN-PIN", exact=True).press("Enter")
        form = first.get_by_role("region", name="Continue later", exact=True)
        save = form.get_by_role("button", name="Save for later", exact=True)
        expect(save).to_be_enabled()
        expect(first.get_by_role("heading", level=1, name="SYN-PIN", exact=True)).to_be_focused()
        form.get_by_role("combobox", name="What to save", exact=True).select_option("missing_fields")
        with first.expect_response(lambda r: continuation_response(r, "POST")) as saved:
            save.press("Enter")
        self.assertEqual(saved.value.status, 200)
        self.assertEqual(saved.value.request.post_data_json["target"], self.exception)
        self.assertEqual(saved.value.request.post_data_json["expectedVersion"], 0)
        expect(form.get_by_role("status")).to_have_text("Saved for later.")
        first.goto(self.base + row_address(self.material))
        expect(first.get_by_role("heading", level=1, name="SYN-FLANGE", exact=True)).to_be_visible()
        self.assertEqual(self.head(first), dict(state="ready", version=1, target=self.exception))
        first.get_by_role("button", name="Sign out", exact=True).click()
        expect(first.get_by_role("form", name="Sign in")).to_be_visible()
        self.assertEqual(first.request.get(self.base + CONTINUATION).status, 401)

        deep = self.view(owner, row_address(self.material))
        expect(deep.get_by_role("heading", level=1, name="SYN-FLANGE", exact=True)).to_be_visible()
        expect(deep).to_have_url(self.base + row_address(self.material))
        expect(deep.get_by_role("region", name="Continue work", exact=True)).to_have_count(0)

        fresh = self.view(owner, viewport=dict(width=390, height=844), is_mobile=True, has_touch=True)
        banner = fresh.get_by_role("region", name="Continue work", exact=True)
        expect(banner).to_contain_text("Saved exception: Missing fields")
        banner.get_by_role("button", name="Continue", exact=True).press("Enter")
        expect(fresh).to_have_url(self.base + row_address(self.exception, issue=True))
        expect(fresh.get_by_role("heading", level=1, name="SYN-PIN", exact=True)).to_be_focused()
        issue = fresh.get_by_role("complementary", name="Exception to continue", exact=True)
        expect(issue.get_by_role("heading", name="Exception to continue", exact=True)).to_be_visible()
        expect(issue).to_contain_text("Missing fields")
        fresh.get_by_role("link", name="Nomenclature · A4", exact=True).first.click()
        expect(fresh.get_by_role("rowheader", name="A4", exact=True)).to_be_focused()
        fresh.get_by_role("link", name="Back to business reading", exact=True).click()
        expect(issue).to_contain_text("Missing fields")

        other = self.view(account(self.base, self.bootstrap))
        expect(other.get_by_role("heading", level=1, name="Documents")).to_be_visible()
        self.assertEqual(self.head(other), dict(state="empty", version=0, target=None))
        expect(other.get_by_role("region", name="Continue work", exact=True)).to_have_count(0)

        reader = self.view(account(self.base, self.bootstrap, "reader"), row_address(self.exception_row))
        expect(reader.get_by_role("heading", level=1, name="SYN-PIN", exact=True)).to_be_visible()
        expect(reader.get_by_role("button", name="Save for later", exact=True)).to_have_count(0)
        self.assertEqual(self.head(reader), dict(state="read_only", version=0, target=None))
        denied = reader.request.post(self.base + CONTINUATION, data=operation(0, self.exception),
                                     headers={"X-Workspace-Request": "1"})
        self.assertEqual(denied.status, 403)

    def test_review_resume_exact_assertion_then_unavailable(self):
        """Resume the returned review assertion, then disclose the stale pointer without exposing its selectors."""
        owner = account(self.base, self.bootstrap)
        cookie = session_for(self.base, owner)
        target = review_target(self.base, cookie, self.material, PRODUCT, 4)
        self.post_as(cookie, 0, target)
        page = self.view(owner, "/#/workspace")
        banner = page.get_by_role("region", name="Continue work", exact=True)
        expect(banner).to_contain_text("You saved an exact review assertion to inspect.")
        banner.get_by_role("button", name="Continue", exact=True).click()
        assertion = target["assertionId"]
        expect(page).to_have_url(f"{self.base}/#/review/{self.bom}/assertion/{assertion}")
        expect(page.locator(f"section[data-assertion-id='{assertion}']")).to_be_visible()
        page.go_back()
        expect(banner.get_by_role("button", name="Continue", exact=True)).to_be_visible()
        original_url = page.url
        status, _, _ = api_json(self.base, f"/api/documents/{self.bom}/reviews/{assertion}/decisions",
                                dict(operationId=operation(0, None)["operationId"], expectedVersion=0,
                                     action="accept", reason="Invented verified field"), cookie)
        self.assertIn(status, {200, 201})
        banner.get_by_role("button", name="Continue", exact=True).press("Enter")
        expect(banner.get_by_role("status")).to_contain_text("The saved task is no longer available")
        expect(banner.get_by_role("link", name="Browse exceptions")).to_be_focused()
        expect(page).to_have_url(original_url)
        expect(banner).not_to_contain_text(assertion)
        self.assertEqual(self.head(page), dict(state="unavailable", version=1, target=None))
        fresh = self.view(owner)
        current = fresh.get_by_role("region", name="Continue work", exact=True)
        expect(current).to_contain_text("The saved task is no longer available")
        expect(current.get_by_role("button", name="Continue", exact=True)).to_have_count(0)
        self.assertEqual(self.head(fresh), dict(state="unavailable", version=1, target=None))
        self.assertNotIn(assertion, fresh.locator("main").inner_text())

    def test_lost_ack_retries_exact_operation_and_conflict_requires_explicit_reload(self):
        """Lose a real committed response, replay its identity, and reject a later stale version."""
        owner = account(self.base, self.bootstrap)
        page = self.view(owner, row_address(self.exception_row))
        save = page.get_by_role("button", name="Save for later", exact=True)
        attempts = []

        def drop_first_ack(route):
            """Commit the first real POST at the server, then drop only the reply to the browser."""
            if route.request.method == "POST":
                attempts.append(route.request.post_data_json)
                if len(attempts) == 1:
                    assert route.fetch().status == 200
                    route.abort("connectionreset")
                    return
            route.continue_()

        page.route("**" + CONTINUATION, drop_first_ack)
        save.click()
        expect(page.get_by_role("alert").filter(has_text="The save could not be confirmed")).to_be_visible()
        self.assertEqual(self.head(page), dict(state="ready", version=1, target=self.exception_row))
        page.get_by_role("button", name="Retry this save").click()
        expect(page.get_by_role("status").filter(has_text="Saved for later.")).to_be_visible()
        self.assertEqual(attempts[0], attempts[1])
        self.post_as(session_for(self.base, owner), 1, self.material)
        page.get_by_role("combobox", name="What to save", exact=True).select_option("missing_fields")
        with page.expect_response(lambda r: continuation_response(r, "POST")) as conflict:
            save.click()
        self.assertEqual((conflict.value.status, conflict.value.request.post_data_json["expectedVersion"]), (409, 1))
        expect(save).to_be_disabled()
        self.assertEqual(self.head(page), dict(state="ready", version=2, target=self.material))
        page.get_by_role("button", name="Reload saved task").click()
        expect(save).to_be_enabled()
        self.assertEqual(len(attempts), 3)
        with page.expect_response(lambda r: continuation_response(r, "POST")) as replacement:
            save.click()
        self.assertEqual(replacement.value.status, 200)
        self.assertEqual(attempts[-1]["expectedVersion"], 2)
        self.assertNotEqual(attempts[-1]["operationId"], attempts[-2]["operationId"])


if __name__ == "__main__":
    unittest.main()
