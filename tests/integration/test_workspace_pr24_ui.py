"""Exercise the combined workspace UI with synthetic API responses and no provider or storage."""
import os
from pathlib import Path
import re
import shutil
import socket
import subprocess
import time
import unittest
from urllib.parse import urlsplit
import urllib.request
from uuid import UUID

from playwright.sync_api import expect, sync_playwright


ROOT = Path(__file__).resolve().parents[2]
DOC = str(UUID(int=111))
TEXT = "Synthetic grade on the second page"
HIT = dict(chunkId=str(UUID(int=3)), documentId=DOC, chunkIndex=0, sourceName="fixture-only.pdf",
           locator="page 2", pageLocator=dict(kind="page", page=2), text=TEXT, model="fixture-model", score=.9)
CLASSIFICATION = "Synthetic private classification"


class WorkspaceCompatibilityBrowser(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start a loopback Vite process and independent Chromium driver."""
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = sock.getsockname()[1]
        cls.base = f"http://127.0.0.1:{port}"
        vite = subprocess.Popen(
            [shutil.which("node"), "node_modules/vite/bin/vite.js", "--mode", "api", "--port", str(port), "--strictPort"],
            cwd=ROOT / "frontend", env=dict(os.environ, VITE_API_MODE="http"),
        )

        def stop_vite():
            """Clean up only the Vite process started by this test."""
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
        """Reset request capture and default to an unavailable optional HS provider."""
        self.uploads = []
        self.traffic = []
        self.errors = []
        self.hs_available = False

    def api(self, route):
        """Return only synthetic data for recognized same-origin calls, and capture upload headers."""
        request = route.request
        path = urlsplit(request.url).path
        self.traffic.append((request.method, path))
        if path == "/api/auth/me":
            return route.fulfill(json=dict(id=str(UUID(int=12)), username="demo.compat",
                                           displayName="Synthetic reviewer", role="admin", active=True))
        if path == "/api/search/stats":
            return route.fulfill(json=dict(embeddingsConfigured=True, model="fixture-model", totalDocuments=1,
                                           indexedDocuments=1, totalChunks=2))
        if path == "/api/search":
            return route.fulfill(json=dict(query=request.post_data_json["query"], model="fixture-model", results=[HIT]))
        if path == "/api/storage/objects":
            return route.fulfill(json=dict(configured=False, bucket="", objects=[]))
        if path == "/api/documents":
            if request.method == "GET":
                return route.fulfill(json=dict(items=[], nextOffset=None, nextCursor=None))
            self.uploads.append(request.headers)
            if "x-ocr-provider" in request.headers:
                return route.fulfill(status=503, json=dict(code="ocr_disabled", title="Fixture disabled"))
            return route.fulfill(status=202, json=dict(id=DOC))
        if path == f"/api/documents/{DOC}":
            return route.fulfill(json=dict(id=DOC, state="Completed", attempt=1))
        if path == f"/api/documents/{DOC}/result":
            return route.fulfill(json=dict(documentId=DOC, version="1", readerVersion="spur/1:fixture", warnings=[],
                                           fragments=[dict(method="ocr", locator=HIT["pageLocator"], text=TEXT)]))
        if path == f"/api/documents/{DOC}/index-status":
            return route.fulfill(json=dict(documentId=DOC, state="Completed", attempt=1, model="fixture-model", chunkCount=2))
        if path == f"/api/documents/{DOC}/chunks":
            return route.fulfill(json=dict(documentId=DOC, sourceName="fixture-only.pdf", mediaType="application/pdf",
                                           byteCount=1024, state="Completed", createdAt="2026-11-28T00:00:00Z", chunks=[]))
        if path == "/api/hs-codes/suggest":
            if not self.hs_available:
                return route.fulfill(status=503, json=dict(code="hs_chat_not_configured", title="Fixture disabled"))
            return route.fulfill(json=dict(productId=request.post_data_json["productId"], model="fixture-hs",
                                           retrievedChunks=1, conflicts=[], suggestions=[dict(
                                               code="000000", description=CLASSIFICATION, relation="partial", confidence=.4,
                                               provenance="ai_suggested", reasoning="Synthetic provenance", sources=[dict(
                                                   documentId=DOC, chunkId=HIT["chunkId"], sourceName=HIT["sourceName"],
                                                   locator=HIT["locator"], matchScore=.9)])]))
        return route.fulfill(status=404, json=dict(code="document_not_found", title="Fixture not found"))

    def page(self, path):
        """Open path with a fresh browser profile whose requests never reach a real backend."""
        page = self.browser.new_page(locale="en-US", service_workers="block")
        self.addCleanup(page.context.close)
        page.route(re.compile(f"^{re.escape(self.base)}/api/"), self.api)
        page.on("pageerror", lambda error: self.errors.append(str(error)))
        page.goto(self.base + "/#/" + path)
        return page

    def test_upload_locale_and_embedded_search_preserve_receipt(self):
        """Verify upload mode keys, language, durable feedback and exact page citation with the new dashboard."""
        page = self.page("documents")
        expect(page.locator(".docs__metrics")).not_to_be_visible()
        page.locator("details.hybrid-tools > summary").click()
        page.locator("details.hybrid-more > summary").click()
        expect(page.locator(".docs__metrics")).to_be_visible()
        expect(page.locator(".sidebar a[href='#/problems']")).to_be_visible()
        expect(page.locator(".sidebar a[href='#/search']")).to_be_visible()
        expect(page.locator(".topbar .search")).to_have_attribute("href", "#/search")
        page.locator("#document-file").set_input_files(dict(name="sample.csv", mimeType="text/csv", buffer=b"sample,value\n"))
        self.assertEqual(self.uploads, [])
        expect(page.locator(".docs__metric").filter(has_text="Vision OCR")).to_contain_text("—")

        page.locator(".lang-toggle button").filter(has_text="ES").click()
        expect(page.locator(".user-card select")).to_have_value("es")
        expect(page.locator("html")).to_have_attribute("lang", "es")
        page.locator("button[value=ocr]").click()
        expect(page.locator("form [role=alert]")).to_be_visible()
        self.assertEqual(self.uploads[0]["accept-language"], "es")
        self.assertEqual(self.uploads[0]["x-workspace-request"], "1")
        page.locator(".user-card select").select_option("en")
        expect(page.locator(".lang-toggle button").filter(has_text="EN")).to_have_attribute("aria-pressed", "true")
        with page.expect_response(lambda response: response.request.method == "POST" and response.url.endswith("/api/documents")):
            page.locator("button[value=ocr]").click()
        self.assertEqual(len(self.uploads), 2, "Disabled OCR must not trigger a local upload")
        self.assertEqual(self.uploads[1]["idempotency-key"], self.uploads[0]["idempotency-key"])
        self.assertEqual(self.uploads[1]["x-ocr-provider"], "spur")
        page.locator("button[value=local]").click()
        expect(page.locator(".docs__alert--ok")).to_contain_text("Accepted sample.csv")
        self.assertNotEqual(self.uploads[2]["idempotency-key"], self.uploads[0]["idempotency-key"])
        self.assertNotIn("x-ocr-provider", self.uploads[2])

        transcript = page.locator("#ocr-transcript-page-2")
        expect(transcript).to_have_value(TEXT)
        page.get_by_role("button", name="Inspect index excerpts").click()
        expect(page.get_by_role("link", name="Open original")).to_have_attribute("href", f"/api/documents/{DOC}/original?download=1")
        page.locator(".docs__search-input").fill("Synthetic grade")
        page.locator(".docs__search-form button[type=submit]").click()
        result = page.locator(".docs__hit a")
        expect(result).to_have_attribute("href", f"#/documents/{DOC}/page/2")
        result.click()
        expect(transcript).to_be_focused()
        self.assertEqual(self.errors, [])

    def test_form_default_is_local_and_never_falls_back_to_ocr(self):
        """A generic submit or unsupported selection is not SPUR authorization."""
        page = self.page("documents")
        file = page.locator("#document-file")
        file.set_input_files(dict(name="invented.png", mimeType="image/png", buffer=b"synthetic"))
        expect(page.locator("button[value=local]")).to_be_disabled()
        file.evaluate("el => el.form.requestSubmit()")
        file.set_input_files(dict(name="invented.pdf", mimeType="application/pdf", buffer=b"synthetic"))
        with page.expect_response(lambda r: r.request.method == "POST" and r.url.endswith("/api/documents")):
            file.evaluate("el => el.form.requestSubmit()")
        self.assertEqual(len(self.uploads), 1)
        self.assertNotIn("x-ocr-provider", self.uploads[0])

    def test_hs_confirmation_stays_private_on_same_browser(self):
        """Show provider unavailability and prevent a confirmed suggestion from joining a public passport."""
        page = self.page("passports/sample")
        page.locator(".hs__form button").click()
        expect(page.locator(".hs__conflicts")).to_have_text("HS suggestions are not enabled.")
        self.hs_available = True
        page.locator(".hs__form button").click()
        page.get_by_role("button", name="Confirm for this session").click()
        expect(page.locator(".pp")).to_contain_text(CLASSIFICATION)
        self.assertFalse(page.evaluate("text => JSON.stringify(localStorage).includes(text)", CLASSIFICATION))

        buyer = page.locator(".qr-card__open").get_attribute("href")
        traffic = list(self.traffic)
        page.goto(buyer)
        expect(page.locator(".pp")).to_be_visible()
        expect(page.locator(".pp")).not_to_contain_text(CLASSIFICATION)
        expect(page.locator(".pp")).not_to_contain_text(HIT["sourceName"])
        self.assertEqual(self.traffic, traffic, "The public route must not access the authenticated API")
        self.assertEqual(self.errors, [])


if __name__ == "__main__":
    unittest.main()
