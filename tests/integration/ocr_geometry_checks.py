"""T3 geometry scenarios on the disposable OCR browser suite and deterministic private reader."""
import uuid

from playwright.sync_api import expect
from geometry_fixtures import banded_image, geometry_pdf
from ocr_stub import FLATTENED
import test_document_api as api
from test_document_worker import wait_state

REVIEW = "ocr_record_boundaries_unverified"


class GeometryChecks:
    def submit_geometry(self, data, media="application/pdf", name="geometry.pdf"):
        """Submit the synthetic data and return its accepted receipt ID for the specified media and name."""
        body, mime = api.form([("file", name, media, data)])
        status, _, receipt = api.DocumentsAPI.http("/api/documents", body, {"Content-Type": mime,
            "Idempotency-Key": str(uuid.uuid4()), "X-OCR-Provider": "spur"})
        self.assertEqual(status, 202, receipt)
        return receipt["id"]

    def reader_pages(self, doc):
        """Return every private reader request's physical page for the synthetic receipt doc."""
        logs = api.compose("logs", "--no-log-prefix", "spur-reader", capture=True).splitlines()
        return [int(line.split()[1]) for line in logs if line.startswith(doc + " ")]

    def test_geometry_mixed_pdf(self):
        """Keep all physical pages in order, including a rotated flattened scan and a blank page."""
        doc = self.submit_geometry(geometry_pdf())
        wait_state(doc, "Completed", 1, 40)
        result = api.DocumentsAPI.http(f"/api/documents/{doc}/result")[2]
        readable = [1, 2, 3, *range(5, 12)]
        self.assertEqual([f["locator"]["page"] for f in result["fragments"]], readable)
        self.assertEqual([f["text"] for f in result["fragments"][:3]],
                         ["Rendered page 1", "Two image objects plus native overlay", FLATTENED])
        self.assertEqual([(w["locator"]["page"], w["code"]) for w in result["warnings"]],
                         [(p, REVIEW if p != 4 else "no_readable_text") for p in range(1, 12)])
        self.assertEqual(self.reader_pages(doc), list(range(1, 12)))
        page = self.workspace_page()
        page.goto(f"{self.url}/{doc}")
        transcript = page.get_by_role("textbox", name="OCR transcript · Page 3")
        warning = page.get_by_role("listitem").filter(has_text="Page 3: OCR did not verify record boundaries")
        expect(transcript).to_have_value(FLATTENED)
        expect(warning).to_be_visible()
        page.reload()
        expect(warning).to_be_visible()
        self.assertEqual(self.reader_pages(doc), list(range(1, 12)))

    def test_geometry_bands_keep_page(self):
        """Check that two billable transport bands remain page 1 with one review warning and no invented region."""
        doc = self.submit_geometry(banded_image(), "image/png", "bands.png")
        wait_state(doc, "Completed", 1, 30)
        result = api.DocumentsAPI.http(f"/api/documents/{doc}/result")[2]
        self.assertEqual(self.reader_pages(doc), [1, 1])
        locator = {"kind": "page", "page": 1}
        self.assertEqual([(f["locator"], f["text"]) for f in result["fragments"]],
                         [(locator, "Band evidence\nBand evidence")])
        self.assertEqual([(w["locator"], w["code"]) for w in result["warnings"]], [(locator, REVIEW)])

    def test_geometry_late_page_failure_is_atomic(self):
        """Decline page 2 after page 1 succeeds; no transcription, warning or index is published."""
        doc = self.submit_geometry(geometry_pdf(late_failure=True))
        status = wait_state(doc, "Failed", 1, 30)
        self.assertEqual(status["failureCode"], "reader_request_rejected")
        self.assertEqual(self.reader_pages(doc), [1, 2])
        result = api.DocumentsAPI.http(f"/api/documents/{doc}/result")
        self.assertEqual((result[0], result[2]["code"]), (409, "processing_failed"))
        self.assertEqual(api.DocumentsAPI.http(f"/api/documents/{doc}/index-status")[2]["state"], "NotApplicable")
