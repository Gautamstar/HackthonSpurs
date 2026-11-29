"""Exercise offline optical reading and its immutable word geometry using invented PDFs."""
import unittest
import uuid

from PIL import Image, ImageDraw, ImageFont
from geometry_fixtures import pdf_image, pdf_stream
from printed_fixtures import pdf_objects
import test_document_api as api
from test_document_worker import wait_state


def synthetic_pdf():
    """Build a digital page, an image-only page and a blank page with no external assets."""
    scan = Image.new("RGB", (900, 600), "white")
    ImageDraw.Draw(scan).text((85, 120), "SCANNED SECOND PAGE", font=ImageFont.load_default(size=48), fill="black")
    objects = ["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Count 3 /Kids [5 0 R 7 0 R 9 0 R] >>",
               "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>", pdf_image(scan)]
    for index, stream in enumerate((b"BT /F1 26 Tf 45 150 Td (DIGITAL FIRST PAGE) Tj ET",
                                    b"q 420 0 0 280 0 0 cm /Scan Do Q", b"")):
        objects.extend((f"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 420 280] /Contents {6 + 2 * index} 0 R "
                        "/Resources << /Font << /F1 3 0 R >> /XObject << /Scan 4 0 R >> >> >>", pdf_stream(stream)))
    return pdf_objects(objects)


def reverse_text_table():
    """Build an invented table with white headings, two aligned parts and a genuinely blank HS cell."""
    stream = [b"0.12 0.16 0.26 rg 40 530 530 28 re f"]
    for y, color, cells in [
        (538, "1 1 1", ("Item", "HS Code", "Quantity")),
        (507, "0 0 0", ("ZX-140", "851762", "17")),
        (479, "0 0 0", ("ZX-240", "", "29")),
    ]:
        for x, text in zip((60, 220, 390), cells):
            if text:
                stream.append(f"{color} rg BT /F1 15 Tf {x} {y} Td ({text}) Tj ET".encode())
    return pdf_objects(["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Count 1 /Kids [4 0 R] >>",
                        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
                        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 5 0 R "
                        "/Resources << /Font << /F1 3 0 R >> >> >>", pdf_stream(b"\n".join(stream))])


class LocalPdfWorker(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start a disposable API and database with no reader, model service or embedding lane."""
        cls.addClassCleanup(api.compose, "--profile", "local-pdf", "down", "-v", "--remove-orphans", "--rmi", "local")
        api.compose("up", "--build", "-d", "--wait", "api")
        api.DocumentsAPI.ready()

    @staticmethod
    def upload(name, media, data):
        """Store synthetic data through ordinary admission with no external OCR header."""
        body, mime = api.form([("file", name, media, data)])
        status, _, result = api.DocumentsAPI.http("/api/documents", body, {
            "Content-Type": mime, "Idempotency-Key": str(uuid.uuid4())})
        assert status == 202, result
        return result["id"]

    def test_local_receipt_publishes_bounded_geometry_without_indexing(self):
        """Check opt-in activation, original pages, exact word text, box coordinates and disjoint queue selection."""
        doc = self.upload("invented-colors.pdf", "application/pdf", synthetic_pdf())
        csv = self.upload("unrelated.csv", "text/csv", b"unrelated,item\nNO-OP,42\n")
        wait_state(doc, "Queued", 0)
        # Do not recreate the already healthy API and its reserved ephemeral test port.
        api.compose("--profile", "local-pdf", "up", "--build", "--no-deps", "-d", "--wait", "pdf-worker")
        wait_state(doc, "Completed", 1, 60)
        result = api.DocumentsAPI.http(f"/api/documents/{doc}/result")[2]
        self.assertEqual(result["readerVersion"], "local-pdf/1:tesseract")
        self.assertEqual([f["text"] for f in result["fragments"]], ["DIGITAL FIRST PAGE", "SCANNED SECOND PAGE"])
        for page, fragment in enumerate(result["fragments"], 1):
            self.assertEqual((fragment["method"], fragment["locator"]), ("ocr", {"kind": "page", "page": page}))
            self.assertEqual([word["text"] for word in fragment["words"]], fragment["text"].split())
            for word in fragment["words"]:
                self.assertGreater(word["width"], 0)
                self.assertGreater(word["height"], 0)
                self.assertGreaterEqual(word["x"], 0)
                self.assertGreaterEqual(word["y"], 0)
                self.assertLessEqual(word["x"] + word["width"], 3000)
                self.assertLessEqual(word["y"] + word["height"], 2000)
        self.assertEqual([(w["locator"]["page"], w["code"]) for w in result["warnings"]],
                         [(1, "ocr_record_boundaries_unverified"), (2, "ocr_record_boundaries_unverified"),
                          (3, "no_readable_text")])
        self.assertEqual(api.DocumentsAPI.http(f"/api/documents/{doc}/index-status")[2]["state"], "NotApplicable")
        wait_state(csv, "Queued", 0)
        self.assert_reverse_text_candidates()

    def assert_reverse_text_candidates(self):
        """Check the actual isolated reading and candidate API conserve physical association and the empty cell."""
        doc = self.upload("invented-contrast.pdf", "application/pdf", reverse_text_table())
        wait_state(doc, "Completed", 1, 60)
        status, _, result = api.DocumentsAPI.http(f"/api/documents/{doc}/candidates")
        self.assertEqual(status, 200)
        rows = {}
        for assertion in result["assertions"]:
            context = assertion.get("rowContext", {})
            if context.get("geometry"):
                row = rows.setdefault(context["rowLine"], {})
                row[assertion["field"]] = assertion["normalizedValue"]
        self.assertEqual(list(rows.values()), [
            {"partId": "ZX-140", "suggestedHs": "851762"},
            {"partId": "ZX-240"},
        ])


if __name__ == "__main__":
    unittest.main()
