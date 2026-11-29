"""Verify real compiled multi-upload UI with synthetic HTTP interception only."""
from collections import Counter
from email.parser import BytesParser
from email.policy import default
import os
import re
import unittest
from urllib.parse import urlsplit

from playwright.sync_api import expect, sync_playwright

from fiche_articles_fixture import BASE, DOC, FicheArticleFixture
from proof_case_browser_stub import DIST

PDF = "10000000-0000-4000-8000-000000000021"
BOOK = "10000000-0000-4000-8000-000000000022"
IMAGE = "10000000-0000-4000-8000-000000000023"
JPEG = "10000000-0000-4000-8000-000000000024"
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
            if filename in ("maybe.xlsx", "photo.JPEG") and sum(entry[0] == filename for entry in self.operations) == 1:
                return route.abort("connectionreset")
            ids = {"parts.csv": DOC, "ok.pdf": PDF, "maybe.xlsx": BOOK, "image.png": IMAGE, "photo.JPEG": JPEG}
            return route.fulfill(status=202, json=dict(id=ids[filename]))
        receipt = next((value for value in [PDF, BOOK, IMAGE, JPEG] if url.path == f"/api/documents/{value}/observations"), None)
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

    def test_mixed_batch_discloses_routes_and_retries_each_uncertain_file_in_place(self):
        """Verify the preflight, independent outcomes and stable local and external replay modes."""
        page, stub = self.open()
        input_ = page.locator("#document-file")
        files = [("parts.csv", "text/csv"), ("ok.pdf", "application/pdf"), ("maybe.xlsx", "application/octet-stream"),
                 ("refuse.pdf", "application/pdf"), ("image.png", "image/png"), ("photo.JPEG", "image/jpeg"),
                 ("legacy.xls", "application/vnd.ms-excel"), ("unknown.zip", "application/zip")]
        input_.set_input_files([dict(name=name, mimeType=media, buffer=(name + " synthetic").encode()) for name, media in files])
        progress = page.get_by_role("list", name="Selected files and progress")
        action = page.get_by_role("button", name="Upload and process", exact=True)

        def row(name):
            """Find the preflight and outcome for the exact invented filename."""
            return progress.get_by_role("listitem").filter(has=page.get_by_text(name, exact=True))

        for name in ("parts.csv", "maybe.xlsx"):
            expect(row(name)).to_contain_text("Local · spreadsheet")
        for name in ("ok.pdf", "refuse.pdf", "image.png", "photo.JPEG"):
            expect(row(name)).to_contain_text("External OCR · SPUR")
        expect(row("legacy.xls")).to_contain_text("Convert to .xlsx before uploading.")
        expect(row("unknown.zip")).to_contain_text("This format cannot be submitted")
        expect(page.locator("form:has(#document-file) button[type=submit]")).to_have_count(1)
        expect(page.get_by_role("button", name="Send to OCR", exact=True)).to_have_count(0)
        expect(action).to_have_accessible_description(
            re.compile(r"sent to SPUR.*only when you submit.*transcripts are indexed", re.I))
        self.assertEqual(stub.operations, [])

        action.press("Enter")
        expect(row("refuse.pdf").get_by_role("status")).to_contain_text("larger than the configured upload limit")
        for name in ("maybe.xlsx", "photo.JPEG"):
            expect(row(name).get_by_role("status")).to_contain_text("Receipt not confirmed")
        expect(row("ok.pdf").get_by_role("status")).to_contain_text("Reading available", timeout=10000)
        self.assertGreaterEqual(stub.status_reads[PDF], 2)
        self.assertEqual([(name, ocr) for name, ocr, _ in stub.operations],
                         [("parts.csv", None), ("ok.pdf", "spur"), ("maybe.xlsx", None), ("refuse.pdf", "spur"),
                          ("image.png", "spur"), ("photo.JPEG", "spur")])
        expect(page).to_have_url(ROUTE)
        expect(row("parts.csv").get_by_role("status")).to_contain_text("Partial reading")
        row("parts.csv").get_by_role("link", name="Open reading result").click()
        expect(page).to_have_url(ROUTE + "/" + DOC + "/fiche")
        page.go_back()
        expect(row("maybe.xlsx").get_by_role("status")).to_contain_text("Receipt not confirmed")
        expect(row("refuse.pdf").get_by_role("status")).to_contain_text("larger than")
        action.press("Enter")
        for name, receipt in (("maybe.xlsx", BOOK), ("photo.JPEG", JPEG)):
            expect(row(name).get_by_role("link", name="Open reading result")).to_have_attribute(
                "href", f"#/documents/{receipt}/fiche")
            replay = [entry for entry in stub.operations if entry[0] == name]
            self.assertEqual(len(replay), 2)
            self.assertEqual(replay[0], replay[1])
            self.assertIsNotNone(replay[0][2])
        expect(action).to_be_disabled()
        expect(row("image.png").get_by_role("link")).to_have_attribute("href", f"#/documents/{IMAGE}/fiche")
        expect(row("legacy.xls")).to_contain_text("Convert to .xlsx before uploading.")
        self.assertEqual(len(stub.operations), 8)
        expect(page).to_have_url(ROUTE)

    def test_legacy_xls_requires_conversion_without_any_post(self):
        """A one-file legacy selection is not eligible for either processor."""
        page, stub = self.open()
        page.locator("#document-file").set_input_files({
            "name": "LEGACY.XLS", "mimeType": "application/vnd.ms-excel", "buffer": b"synthetic legacy file"})
        expect(page.get_by_text("Convert to .xlsx before uploading.", exact=False)).to_be_visible()
        expect(page.get_by_role("button", name="Upload and process", exact=True)).to_be_disabled()
        self.assertEqual(stub.operations, [])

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
