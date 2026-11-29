"""Run keyboard, pointer and error recovery checks in the compiled proof-case UI."""
import os
import unittest

from playwright.sync_api import expect, sync_playwright

from contextual_review_stub import ContextualReviewStub
from proof_case_browser_stub import DIST, MATERIAL, SECOND, operand
from test_proof_case_ui import case_address


class ContextualReviewUi(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Use the compiled browser bundle and an installed Chromium channel."""
        assert (DIST / "index.html").is_file(), "Build frontend before running this test."
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def scenario(self, width=1280):
        """Open a paired case with long, synthetic cited lists in a clean browser."""
        backend = ContextualReviewStub()
        context = self.browser.new_context(locale="en-US", viewport=dict(width=width, height=720),
                                           service_workers="block", has_touch=width < 600)
        self.addCleanup(context.close)
        context.route("**/*", backend.respond)
        page = context.new_page()
        page.goto(case_address(SECOND))
        claims = page.locator("details.case-claims")
        expect(claims).to_have_count(2)
        for disclosure in claims.all():
            disclosure.locator("summary").click()
        return page, backend, claims.nth(0), claims.nth(1)

    def test_keyboard_pending_escape_and_another_claim_pointer_cancel(self):
        """Keep focus on the trigger while reading, then focus inline editor, close it and switch operands."""
        page, backend, material, source = self.scenario()
        first = material.get_by_role("button", name="Review: Line identifier", exact=True)
        another = source.get_by_role("button", name="Review: Part identifier", exact=True)
        backend.hold_read = True
        first.press("Enter")
        expect(first).to_be_focused()
        expect(first).to_have_attribute("aria-expanded", "true")
        editor = material.get_by_role("region", name="Review: Line identifier")
        expect(editor.get_by_role("status")).to_contain_text("Loading review")
        expect(another).to_be_disabled()
        backend.release_read()
        heading = editor.get_by_role("heading", name="Review: Line identifier")
        expect(heading).to_be_focused()
        expect(heading).to_be_in_viewport()
        expect(editor.get_by_text("As printed: 10", exact=True)).to_be_visible()
        expect(editor.get_by_role("button", name="Accept", exact=True)).to_be_visible()
        heading.press("Escape")
        expect(first).to_be_focused()
        expect(first).to_have_attribute("aria-expanded", "false")
        expect(editor).to_have_count(0)

        another.click()
        other_editor = source.get_by_role("region", name="Review: Part identifier")
        expect(other_editor.get_by_role("heading")).to_be_focused()
        other_editor.get_by_role("button", name="Correct", exact=True).click()
        other_editor.get_by_role("textbox", name="Corrected value").fill("UNSAVED")
        other_editor.get_by_role("button", name="Cancel", exact=True).click()
        expect(another).to_be_focused()
        expect(other_editor).to_have_count(0)
        expect(page.get_by_role("heading", name="Evidence decisions for this input")).to_be_visible()
        self.assertEqual((backend.review_posts, backend.posts), ([], []))

    def test_pointer_save_reopens_same_source_disclosure_with_updated_claim_and_focus(self):
        """Refresh the exact reviewed assertion, not its neighbor, and never write proof."""
        _, backend, material, source = self.scenario(390)
        button = source.get_by_role("button", name="Review: Part identifier", exact=True)
        button.click()
        editor = source.get_by_role("region", name="Review: Part identifier")
        expect(editor.get_by_role("heading")).to_be_focused()
        expect(editor.get_by_role("heading")).to_be_in_viewport()
        editor.get_by_role("button", name="Correct", exact=True).click()
        editor.get_by_role("textbox", name="Corrected value").fill("SYN-CHANGED")
        editor.get_by_role("textbox", name="Decision reason").fill("Checked the original synthetic cell.")
        editor.get_by_role("button", name="Save correction").click()
        expect(button).to_be_focused()
        expect(button).to_be_in_viewport()
        expect(button).to_have_attribute("aria-expanded", "false")
        expect(editor).to_have_count(0)
        expect(source.get_by_role("status")).to_have_text("Review saved. No source was linked.")
        expect(source.get_by_text("Current reviewed value: SYN-CHANGED", exact=True)).to_be_visible()
        expect(source.get_by_text("As printed: SYN-SPACER", exact=False)).to_be_visible()
        expect(material.locator("summary")).to_be_visible()
        assertion = next(c["assertionId"] for c in operand(SECOND)["assertions"] if c["field"] == "partId")
        self.assertEqual(len(backend.review_posts), 1)
        address, body = backend.review_posts[0]
        self.assertEqual((address, body["action"], body["expectedVersion"]), ((SECOND, assertion), "correct", 1))
        self.assertEqual(backend.posts, [])

    def test_inline_read_error_and_unconfirmed_save_preserve_exact_draft(self):
        """Recover the same editor after a failed read and replay an unconfirmed write without discarding inputs."""
        for failure in ("lost_ack", "failed_confirmation"):
            with self.subTest(failure=failure):
                _, backend, material, _ = self.scenario()
                button = material.get_by_role("button", name="Review: Part identifier", exact=True)
                backend.fail_read = True
                button.press("Enter")
                editor = material.get_by_role("region", name="Review: Part identifier")
                expect(editor.get_by_role("heading")).to_be_focused()
                expect(editor.get_by_role("alert")).to_be_visible()
                editor.get_by_role("button", name="Try again").click()
                expect(editor.get_by_role("heading")).to_be_focused()
                editor.get_by_role("button", name="Correct", exact=True).click()
                value = editor.get_by_role("textbox", name="Corrected value")
                reason = editor.get_by_role("textbox", name="Decision reason")
                value.fill("SYN-NETWORK-RETRY")
                reason.fill("Keep this exact draft.")
                backend.lose_ack = failure == "lost_ack"
                backend.fail_head_after_ack = failure == "failed_confirmation"
                editor.get_by_role("button", name="Save correction").click()
                retry = editor.get_by_role("button", name="Retry the same decision", exact=True)
                expect(retry).to_be_visible()
                retry.press("Escape")
                expect(editor).to_be_visible()
                expect(editor.get_by_role("button", name="Close review")).to_be_disabled()
                expect(value).to_have_value("SYN-NETWORK-RETRY")
                expect(reason).to_have_value("Keep this exact draft.")
                retry.click()
                expect(button).to_be_focused()
                expect(editor).to_have_count(0)
                self.assertEqual(len(backend.review_posts), 2)
                self.assertEqual(backend.review_posts[0], backend.review_posts[1])
                self.assertEqual(backend.review_posts[0][0][0], MATERIAL)
                self.assertEqual(backend.posts, [])


if __name__ == "__main__":
    unittest.main()
