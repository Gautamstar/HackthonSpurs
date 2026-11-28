"""Check the exact, private reading disclosure in Chromium using only intercepted synthetic results."""
import json
import os
import shutil
import socket
import subprocess
import time
import unittest
import urllib.request
from pathlib import Path
from urllib.parse import urlsplit

from playwright.sync_api import expect, sync_playwright

from receipt_review_stub import PDF, RECEIPT, ReviewStub, reading

ROOT = Path(__file__).resolve().parents[2]
WIDE_NUMBER = "9007199254740993123456789.123456789012345678900"
MARKUP = "<b data-json-text>synthetic literal</b>"


def source_json(receipt):
    """Create exact wire text with future fields, precise numbers, escapes and significant lexical formatting."""
    known = json.dumps(reading(receipt), ensure_ascii=True)
    return (known[:-1] + ',\r\n  "futureField": {"decimal": ' + WIDE_NUMBER +
            ', "literal": ' + json.dumps(MARKUP) + ', "escaped": "\\u00e9"}\r\n}\r\n')


class OriginalJsonBrowser(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Run the real frontend against intercepted API calls, with no server database."""
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = sock.getsockname()[1]
        cls.base = f"http://127.0.0.1:{port}"
        vite = subprocess.Popen(
            [shutil.which("node"), "node_modules/vite/bin/vite.js", "--mode", "api", "--port", str(port), "--strictPort"],
            cwd=ROOT / "frontend", env=dict(os.environ, VITE_API_MODE="http"),
        )

        def stop_vite():
            """Stop only the Vite subprocess owned by this fixture."""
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

    def open_receipt(self, state="Completed", denial=None):
        """Open a fresh authenticated reader context with the desired first-receipt response."""
        page = self.browser.new_page(locale="en-US", service_workers="block")
        self.addCleanup(page.context.close)
        self.fetched = []
        api = ReviewStub()

        def handle(route):
            """Serve exact text for fixture results and let the shared stub handle workspace routes."""
            path = urlsplit(route.request.url).path
            if path.endswith("/result"):
                receipt = path.split("/")[-2]
                self.fetched.append(receipt)
                if receipt == RECEIPT and denial:
                    return api.problem(route, *denial)
                return route.fulfill(body=source_json(receipt), content_type="application/json",
                                     headers={"Cache-Control": "no-store"})
            if path == f"/api/documents/{RECEIPT}" and state != "Completed":
                return route.fulfill(json={"id": RECEIPT, "state": state, "attempt": 1,
                                           **({"failureCode": "unreadable_file"} if state == "Failed" else {})})
            if path.endswith("/index-status"):
                return route.fulfill(json={"id": path.split("/")[-2], "state": "NotApplicable",
                                           "attempt": 0, "chunkCount": 0})
            if path == "/api/auth/logout":
                return route.fulfill(status=204)
            return api.handle(route)

        page.route("**/*", handle)
        page.context.add_cookies([{"name": "role", "value": "reader", "url": self.base, "httpOnly": True}])
        page.goto(f"{self.base}/#/documents/{RECEIPT}")
        return page

    def test_exact_result_is_disclosed_without_refetch_or_cross_receipt_leak(self):
        """Keep raw workbook/PDF payloads exact, escape markup, and reset the disclosure on navigation."""
        page = self.open_receipt()
        show = page.get_by_role("button", name="View original JSON")
        raw = page.locator("#document-original-json")
        expect(show).to_have_attribute("aria-expanded", "false")
        expect(raw).to_be_hidden()
        self.assertEqual(raw.text_content(), "")
        show.press("Enter")
        expect(raw).to_be_visible()
        expect(page.get_by_role("region", name="Original JSON")).to_be_visible()
        self.assertEqual(raw.text_content(), source_json(RECEIPT))
        expect(page.locator("[data-json-text]")).to_have_count(0)
        hide = page.get_by_role("button", name="Hide original JSON")
        expect(hide).to_have_attribute("aria-expanded", "true")
        hide.click()
        expect(raw).to_be_hidden()
        show.click()
        expect(raw).to_be_visible()
        self.assertEqual(self.fetched, [RECEIPT])
        payload_stored = page.evaluate(
            "(n) => [localStorage, sessionStorage].some(s => JSON.stringify(s).includes(n))", WIDE_NUMBER)
        self.assertFalse(payload_stored)
        page.get_by_role("combobox", name="Language", exact=True).select_option("es")
        expect(page.get_by_role("button", name="Ocultar JSON original")).to_be_visible()
        page.get_by_role("combobox", name="Idioma", exact=True).select_option("fr")
        expect(page.get_by_role("button", name="Masquer le JSON original")).to_be_visible()
        self.assertEqual(raw.text_content(), source_json(RECEIPT))

        page.evaluate("(id) => { location.hash = '#/documents/' + id; }", PDF)
        expect(raw).to_be_hidden()
        page.get_by_role("button", name="Afficher le JSON original").click()
        expect(raw).to_be_visible()
        self.assertEqual(raw.text_content(), source_json(PDF))
        self.assertEqual(self.fetched, [RECEIPT, PDF])
        expect(page.locator("#ocr-transcript-page-1")).to_have_value("Invoice number: INV-FX1")

    def test_unpublished_or_refused_results_do_not_disclose_json(self):
        """Do not offer raw source for a queued, failed or authorization-refused receipt."""
        for state, expected_status, denial, fetched in [
            ("Queued", "Queued", None, []),
            ("Failed", "Failed", None, []),
            ("Completed", "Your role does not allow this action", (403, "forbidden"), [RECEIPT]),
        ]:
            with self.subTest(state=state):
                page = self.open_receipt(state, denial)
                expect(page.get_by_role("status")).to_contain_text(expected_status)
                expect(page.get_by_role("button", name="View original JSON")).to_have_count(0)
                expect(page.locator("#document-original-json")).to_have_count(0)
                self.assertEqual(self.fetched, fetched)

    def test_sign_out_unmounts_the_open_source(self):
        """Ensure signing out removes the original JSON and the entire private receipt view."""
        page = self.open_receipt()
        page.get_by_role("button", name="View original JSON").click()
        expect(page.get_by_role("region", name="Original JSON")).to_be_visible()
        page.get_by_role("button", name="Sign out").click()
        expect(page.get_by_role("heading", name="Sign in")).to_be_visible()
        expect(page.locator("#document-original-json")).to_have_count(0)


if __name__ == "__main__":
    unittest.main(verbosity=2)
