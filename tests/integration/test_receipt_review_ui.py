"""Exercise T7 in Chromium with intercepted, invented T6 responses and no database."""
import os
import re
from pathlib import Path
import shutil
import socket
import subprocess
import time
import unittest
import urllib.request

from playwright.sync_api import expect, sync_playwright

from receipt_review_stub import ADMIN, ALTERNATIVE_A, COST, ORIGIN, PAGE, PDF, RECEIPT, SHEET, USD, ReviewStub

ROOT = Path(__file__).resolve().parents[2]


class ReceiptReviewBrowser(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start only a loopback Vite instance and an isolated browser driver."""
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = sock.getsockname()[1]
        cls.base = f"http://127.0.0.1:{port}"
        vite = subprocess.Popen(
            [shutil.which("node"), "node_modules/vite/bin/vite.js", "--mode", "api", "--port", str(port), "--strictPort"],
            cwd=ROOT / "frontend", env=dict(os.environ, VITE_API_MODE="http"),
        )

        def stop_vite():
            """Clean up only the test's Vite subprocess."""
            vite.terminate()
            vite.wait(timeout=10)
        cls.addClassCleanup(stop_vite)
        for _ in range(60):
            if vite.poll() is not None:
                raise RuntimeError("Vite exited before serving the test")
            try:
                with urllib.request.urlopen(cls.base, timeout=1):
                    break
            except OSError:
                time.sleep(.25)
        else:
            raise RuntimeError("Vite did not start")
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def setUp(self):
        """Start independent fixture decision state for each test case."""
        self.api = ReviewStub()

    def page(self, route, role="admin"):
        """Open a clean browser context, with only a synthetic session marker and intercepted API."""
        page = self.browser.new_page(locale="en-US", service_workers="block")
        self.addCleanup(page.context.close)
        page.route("**/*", self.api.handle)
        page.context.add_cookies([{"name": "role", "value": role, "url": self.base, "httpOnly": True}])
        page.goto(self.base + "#/" + route)
        return page

    def open_assertion(self, assertion, role="admin", receipt=RECEIPT):
        """Open one versioned assertion by its standalone private link."""
        page = self.page(f"review/{receipt}/assertion/{assertion}", role)
        return page, page.locator(f"section[data-assertion-id='{assertion}']")

    def test_known_receipt_citations_tracker_and_problems(self):
        """Navigate independently of storage, review a native cost, and preserve separated source gaps."""
        self.api.append(RECEIPT, USD)
        page = self.page("review")
        page.evaluate("localStorage.setItem('origin-vault:intake', JSON.stringify({ documents: [{ id: 'ignore-me', name: 'unsafe-old-name' }] }))")
        expect(page.get_by_text("unsafe-old-name")).to_have_count(0)
        page.get_by_role("button", name="Next page", exact=True).click()
        page.locator(f'a[data-receipt-id="{RECEIPT}"]').click()
        page.get_by_role("button", name="Load more assertions").click()
        expect(page.locator(f"li[data-assertion-id='{USD}']")).to_be_visible()
        page.locator(f"li[data-assertion-id='{COST}'] a").click()
        source = page.get_by_role("region", name="Original source")
        expect(source.get_by_text("Formula cache")).to_be_visible()
        page.get_by_role("button", name="Accept", exact=True).click()
        expect(page.get_by_text("Decision saved and confirmed.")).to_be_visible()
        page.get_by_role("link", name="View reviewed receipt evidence").click()
        tracker = page.get_by_role("region", name="Reviewed receipt evidence")
        row = tracker.locator(f"tr[data-assertion-id='{COST}']")
        expect(row.locator("[data-reviewed-value]")).to_have_text("914.28")
        expect(row.locator("[data-reviewed-unit]")).to_have_text("CAD")
        expect(tracker.locator(f"tr[data-assertion-id='{ORIGIN}'] [data-reviewed-value]")).to_have_text("No reviewed value")
        expect(tracker.locator(f"tr[data-assertion-id='{USD}'] [data-reviewed-unit]")).to_have_text("USD")
        self.assertEqual(tracker.locator(f"tr[data-assertion-id='{COST}']").evaluate("(el) => el.closest('section').querySelector('h3').innerText"),
                         f"{SHEET} · row 2 · header A1–C1")
        self.assertEqual(tracker.locator(f"tr[data-assertion-id='{USD}']").evaluate("(el) => el.closest('section').querySelector('h3').innerText"),
                         f"{SHEET} · row 2 · header E1–H1")
        expect(tracker.locator("[data-cost-basis='unitCost']")).to_contain_text(re.compile(
            r"2 reviewed with a value out of 2 projected.*1 reviewed in CAD.*1 reviewed in USD", re.S))
        row.get_by_role("link", name=f"Open source at {SHEET} · B2").click()
        expect(page.locator("[data-reading-cell='B2']")).to_be_focused()
        page.reload()
        expect(page.locator("[data-reading-cell='B2']")).to_be_focused()
        page.get_by_role("link", name="Review this receipt").click()
        page.get_by_role("link", name="View receipt gaps").click()
        gaps = page.get_by_role("region", name="Receipt review gaps")
        expect(gaps.get_by_text(re.compile("^No cost assertion was located")).first).to_be_visible()
        expect(gaps.locator(f"tr[data-assertion-id='{ALTERNATIVE_A}']")).to_contain_text("Conflicting source values")
        expect(gaps.locator(f"tr[data-assertion-id='{ORIGIN}']")).to_contain_text("Source unresolved")
        expect(gaps.locator(f"tr[data-assertion-id='{COST}']")).to_have_count(0)
        page.goto(self.base + "#/review")
        expect(page.get_by_role("navigation", name="Recent receipts on this device").get_by_role("link", name=RECEIPT)).to_be_visible()

    def test_reader_and_page_citation_never_show_admin_controls(self):
        """Open a historical page assertion in a separate reader context and keep raw text while switching locale."""
        self.api.append(PDF, PAGE)
        self.api.exclude.add(PAGE)
        page, details = self.open_assertion(PAGE, "reader", PDF)
        expect(details.locator("[data-reviewed-value]")).to_have_text("INV-FX1")
        expect(details.get_by_role("button", name="Accept", exact=True)).to_have_count(0)
        details.get_by_text("Decision history", exact=True).click()
        expect(details.get_by_text(f"Reviewer account: {ADMIN}", exact=False)).to_be_visible()
        page.get_by_label("Language").select_option("fr")
        expect(details.get_by_text("Valeur validée par une personne")).to_be_visible()
        page.get_by_role("link", name="Ouvrir la source à Page 1").click()
        expect(page.locator("#ocr-transcript-page-1")).to_be_focused()
        expect(page.locator("#ocr-transcript-page-1")).to_have_value("Invoice number: INV-FX1")
        self.assertTrue(any(language == "fr" and path.endswith("/result") for _, path, _, language in self.api.reads))

    def test_conflict_retry_preserves_intent_and_reads_the_current_head(self):
        """Keep stale drafts uncommitted, retry the exact ambiguous operation, and display any newer head."""
        page, details = self.open_assertion(COST)
        expect(details.get_by_text("Version 0", exact=False)).to_be_visible()
        self.api.append(RECEIPT, COST, "reject")
        details.get_by_role("button", name="Accept", exact=True).click()
        expect(details.get_by_role("alert")).to_contain_text("This assertion has changed")
        expect(details.get_by_role("button", name="Accept", exact=True)).to_be_disabled()
        details.get_by_role("button", name="Reload latest review").click()
        expect(details.locator("dd").filter(has_text="Version 1")).to_be_visible()
        details.get_by_role("button", name="Correct", exact=True).click()
        details.get_by_label("Corrected value").fill("915.30")
        details.get_by_label("Corrected unit").fill("CAD")
        details.get_by_label("Decision reason").fill("Synthetic correction")
        self.api.write_failure = (503, "unknown_error")
        details.get_by_role("button", name="Save correction").click()
        expect(details.get_by_role("alert")).to_contain_text("could not confirm")
        self.api.write_failure = "lost_then_superseded"
        details.get_by_role("button", name="Retry the same decision").click()
        expect(details.get_by_role("alert")).to_contain_text("could not confirm")
        details.get_by_role("button", name="Retry the same decision").click()
        expect(details.get_by_text("A newer decision is shown", exact=False)).to_be_visible()
        expect(details.locator("[data-reviewed-value]")).to_have_text("No reviewed value")
        self.assertEqual(self.api.posts[1], self.api.posts[2])
        self.assertEqual(self.api.posts[2], self.api.posts[3])
        self.assertNotEqual(self.api.posts[0]["operationId"], self.api.posts[3]["operationId"])
        self.assertEqual(self.api.posts[3]["expectedVersion"], 1)
        details.get_by_text("Decision history", exact=True).click()
        expect(details.get_by_text("915.30 CAD", exact=False)).to_be_visible()
        expect(page.get_by_role("region", name="Original source").get_by_text("914.28", exact=True).first).to_be_visible()

    def test_confirmation_requires_head_and_pages_history(self):
        """Keep a successful POST unconfirmed after a failed head GET; replay is not necessary after a definitive response."""
        for _ in range(25):
            self.api.append(RECEIPT, COST, "unresolved")
        _, details = self.open_assertion(COST)
        expect(details.locator("dd").filter(has_text="Version 25")).to_be_visible()
        self.api.write_failure = "detail_unavailable"
        details.get_by_role("button", name="Accept", exact=True).click()
        expect(details.get_by_role("alert")).to_contain_text("could not confirm")
        expect(details.locator("[data-reviewed-value]")).to_have_text("No reviewed value")
        expect(details.get_by_role("button", name="Retry the same decision")).to_have_count(0)
        self.api.detail_problem = None
        details.get_by_role("button", name="Reload latest review").click()
        expect(details.locator("[data-reviewed-value]")).to_have_text("914.28 CAD")
        details.get_by_text("Decision history", exact=True).click()
        details.get_by_role("button", name="Load more history").click()
        expect(details.locator("ol").get_by_text("Version 26", exact=False)).to_be_visible()
        self.assertEqual(len(self.api.posts), 1)
    def test_failed_reads_and_writes_do_not_look_successful(self):
        """Report pending and failed reads, refuse unsupported values, and handle 403/401 without a false approval."""
        for code in ["result_not_ready", "processing_failed"]:
            self.api.list_problem = (409, code)
            page = self.page(f"products/{RECEIPT}")
            expect(page.get_by_role("region", name="Reviewed receipt evidence").get_by_role("alert")).to_be_visible()
            expect(page.locator("[data-cost-basis]")).to_have_count(0)
        self.api.list_problem = None
        page, details = self.open_assertion(ORIGIN)
        expect(details.get_by_role("button", name="Accept", exact=True)).to_be_disabled()
        expect(details.get_by_role("button", name="Correct", exact=True)).to_be_disabled()
        self.api.write_failure = (403, "forbidden")
        details.get_by_role("button", name="Reject", exact=True).click()
        expect(details.get_by_role("alert")).to_contain_text("Your role does not allow this action")
        expect(details.locator("[data-reviewed-value]")).to_have_text("No reviewed value")
        details.get_by_role("button", name="Reload latest review").click()
        self.api.write_failure = (401, "authentication_required")
        details.get_by_role("button", name="Leave unresolved", exact=True).click()
        expect(page.get_by_role("heading", name="Sign in")).to_be_visible()
        expect(page.locator("[data-assertion-id]")).to_have_count(0)


if __name__ == "__main__":
    unittest.main()
