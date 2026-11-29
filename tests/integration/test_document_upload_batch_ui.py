"""Verify real compiled multi-upload UI with synthetic HTTP interception only."""
from collections import Counter
from email.parser import BytesParser
from email.policy import default
import os
import unittest
from urllib.parse import urlsplit

from playwright.sync_api import expect, sync_playwright

from fiche_articles_fixture import BASE, DOC, FicheArticleFixture
from proof_case_browser_stub import DIST

PDF = "10000000-0000-4000-8000-000000000021"
BOOK = "10000000-0000-4000-8000-000000000022"
IMAGE = "10000000-0000-4000-8000-000000000023"
ROUTE = BASE + "/#/documents"


class UploadFixture(FicheArticleFixture):
    """Apply distinct terminal states and force one replayable acknowledgement failure."""

    def __init__(self):
        """Track synthetic operations by original filename and all status requests by accepted ID."""
        super().__init__("admin")
        self.operations = []
        self.status_reads = Counter()

    def respond(self, route):
        """Inspect only invented multipart payload headers; never contact a provider or server."""
        req = route.request
        url = urlsplit(req.url)
        if url.netloc != urlsplit(BASE).netloc:
            return super().respond(route)
        if url.path == "/api/documents" and req.method == "POST":
            content_type = req.header_value("content-type")
            wire = ("Content-Type: " + content_type + "\r\nMIME-Version: 1.0\r\n\r\n").encode()
            message = BytesParser(policy=default).parsebytes(wire + req.post_data_buffer)
            filename = message.get_payload(0).get_filename()
            self.operations.append((filename, req.header_value("x-ocr-provider"), req.header_value("idempotency-key")))
            if filename == "refuse.pdf":
                return route.fulfill(status=413, json=dict(code="file_too_large"))
            if filename == "maybe.xlsx" and sum(entry[0] == filename for entry in self.operations) == 1:
                return route.abort("connectionreset")
            ids = {"parts.csv": DOC, "ok.pdf": PDF, "maybe.xlsx": BOOK, "image.png": IMAGE}
            return route.fulfill(status=202, json=dict(id=ids[filename]))
        receipt = next((value for value in [PDF, BOOK, IMAGE] if url.path == f"/api/documents/{value}/observations"), None)
        if receipt:
            self.status_reads[receipt] += 1
            pending = receipt == PDF and self.status_reads[receipt] == 1
            return route.fulfill(json=dict(status="awaiting_reading" if pending else "available", failureCode=None))
        return super().respond(route)


class UploadBatchUi(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Run the production frontend under the installed Chromium browser."""
        assert (DIST / "index.html").is_file(), "Build frontend before running this test."
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def open(self):
        """Use a fresh browser context and a fully synthetic private administrator."""
        stub = UploadFixture()
        context = self.browser.new_context(locale="en-US", viewport=dict(width=390, height=844), service_workers="block")
        self.addCleanup(context.close)
        context.route("**/*", stub.respond)
        page = context.new_page()
        page.goto(ROUTE)
        return page, stub

    def test_mixed_batch_keeps_visible_outcomes_and_ocr_never_includes_locals(self):
        """Submit once locally, inspect one exact receipt, replay only its uncertain peer and explicitly send the image."""
        page, stub = self.open()
        input_ = page.locator("#document-file")
        files = [("parts.csv", "text/csv"), ("ok.pdf", "application/pdf"), ("maybe.xlsx", "application/octet-stream"),
                 ("refuse.pdf", "application/pdf"), ("image.png", "image/png"), ("unknown.zip", "application/zip")]
        input_.set_input_files([dict(name=name, mimeType=media, buffer=(name + " synthetic").encode()) for name, media in files])
        progress = page.get_by_role("list", name="Selected files and progress")
        local = page.get_by_role("button", name="Upload supported files locally")
        ocr = page.get_by_role("button", name="Send to OCR")
        consent = page.locator("#external-processing")
        expect(consent.get_by_role("listitem")).to_have_text(["image.png"])
        self.assertEqual(stub.operations, [])

        local.press("Enter")
        refused = progress.get_by_role("listitem").filter(has_text="refuse.pdf")
        uncertain = progress.get_by_role("listitem").filter(has_text="maybe.xlsx")
        failed_format = progress.get_by_role("listitem").filter(has_text="unknown.zip")
        pdf = progress.get_by_role("listitem").filter(has_text="ok.pdf")
        expect(refused.get_by_role("status")).to_have_text("This file is larger than the configured upload limit.")
        expect(failed_format.get_by_role("status")).to_have_text("This format cannot be submitted from this selection.")
        expect(uncertain.get_by_role("status")).to_contain_text("Receipt not confirmed")
        expect(pdf.get_by_role("status")).to_contain_text("Reading available", timeout=10000)
        self.assertGreaterEqual(stub.status_reads[PDF], 2)
        self.assertEqual([(filename, ocr_mode) for filename, ocr_mode, _ in stub.operations],
                         [("parts.csv", None), ("ok.pdf", None), ("maybe.xlsx", None), ("refuse.pdf", None)])
        expect(page).to_have_url(ROUTE)
        parts = progress.get_by_role("listitem").filter(has_text="parts.csv")
        expect(parts.get_by_role("status")).to_contain_text("Partial reading")
        parts.get_by_role("link", name="Open reading result").click()
        expect(page).to_have_url(ROUTE + "/" + DOC + "/fiche")
        page.go_back()
        expect(uncertain.get_by_role("status")).to_contain_text("Receipt not confirmed")
        expect(refused.get_by_role("status")).to_contain_text("larger than")
        local.press("Enter")
        expect(uncertain.get_by_role("link", name="Open reading result")).to_have_attribute("href", f"#/documents/{BOOK}/fiche")
        replay = [entry for entry in stub.operations if entry[0] == "maybe.xlsx"]
        self.assertEqual(len(replay), 2)
        self.assertEqual(replay[0], replay[1])
        self.assertIsNotNone(replay[0][2])
        expect(consent.get_by_role("listitem")).to_have_text(["image.png"])
        ocr.press("Enter")
        expect(progress.get_by_role("listitem").filter(has_text="image.png").get_by_role("link")).to_be_visible()
        self.assertEqual([entry[:2] for entry in stub.operations if entry[1]], [("image.png", "spur")])
        expect(ocr).to_have_count(0)
        expect(page).to_have_url(ROUTE)

    def test_selection_discloses_duplicate_and_limit_without_transmission(self):
        """Exclude duplicate metadata and the overflow selection, without silently sending any attachment."""
        page, stub = self.open()
        page.locator("#document-file").evaluate("""input => {
          const transfer = new DataTransfer();
          for (let index = 0; index <= 11; index++) {
            transfer.items.add(new File(['invented'], index <= 1 ? 'same.csv' : `part-${index}.csv`,
              { type: 'text/csv', lastModified: 1700000000000 }));
          }
          input.files = transfer.files;
          input.dispatchEvent(new Event('change', { bubbles: true }));
        }""")
        progress = page.get_by_role("list", name="Selected files and progress")
        expect(progress.get_by_role("listitem")).to_have_count(10)
        expect(page.get_by_text("Skipped 1 repeated selection(s) with identical file information.")).to_be_visible()
        expect(page.get_by_text("Select up to 10 files at a time. 1 file(s) were not added.")).to_be_visible()
        self.assertEqual(stub.operations, [])


if __name__ == "__main__":
    unittest.main()
