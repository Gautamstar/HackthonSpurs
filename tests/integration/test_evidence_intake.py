"""Exercise the upload policy and provider-call gate in a disposable offline OCR stack."""
import io
import os
from pathlib import Path
import unittest
import uuid
import zipfile

import test_document_api as api
from intake_fixtures import JPEG, PNG, gray_png, incremental_pdf, rewrite_package
from printed_fixtures import office, pdf
from test_document_worker import wait_state

FIXTURES = Path(__file__).resolve().parent / "fixtures"
XLSX = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"


class EvidenceIntake(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Enable explicit OCR against the loopback test stub, never the live provider."""
        previous = api.ENV.copy()
        cls.addClassCleanup(api.ENV.update, previous)
        cls.addClassCleanup(api.ENV.clear)
        api.ENV.update(COMPOSE_FILE=os.pathsep.join([api.ENV["COMPOSE_FILE"], "compose.spur.yaml",
                       "tests/integration/compose.ocr-test.yaml"]),
                       UPLOAD_MAX_BYTES="1048576", SPUR_API_KEY="unused-test-only",
                       SPUR_OCR_MODEL="offline-test", SPUR_OCR_ENDPOINT="https://unused.invalid")
        cls.addClassCleanup(api.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
        api.compose("up", "--build", "-d", "--wait")
        api.DocumentsAPI.ready()

    @staticmethod
    def submit(data, media, spur=True, key=None):
        """Upload data with optional OCR and replay key; deliberately do not match the display name to media."""
        body, typ = api.form([("file", "../untrusted.bin", media, data)])
        headers = {"Content-Type": typ, "Idempotency-Key": key or str(uuid.uuid4())}
        if spur:
            headers["X-OCR-Provider"] = "spur"
        return api.DocumentsAPI.http("/api/documents", body, headers)

    @staticmethod
    def calls(doc):
        """Read the synthetic receipt's page-call records, never request payloads."""
        logs = api.compose("logs", "--no-log-prefix", "spur-reader", capture=True)
        return [int(line.split()[1]) for line in logs.splitlines() if line.startswith(doc + " ")]

    def test_modes_and_replay(self):
        """Isolate stored PDF, native XLSX and explicitly printed OCR; verify replay and location types."""
        for data, media in [(incremental_pdf(), "application/pdf"), (office("xlsx")[2], XLSX)]:
            status, _, local = self.submit(data, media, spur=False)
            self.assertEqual(status, 202, local)
            wait_state(local["id"], "Completed", 1, 60)
            path = "/api/documents/" + local["id"]
            result = api.DocumentsAPI.http(path + "/result")[2]
            if media == XLSX:
                self.assertEqual(result["readerVersion"], "workbook/1")
                self.assertEqual(result["fragments"], [{
                    "locator": {"kind": "cells", "sheet": "Demo", "range": "A1"}, "method": "native",
                    "text": "Demo", "cell": {"kind": "text", "source": "literal"},
                }])
            else:
                self.assertEqual(result["readerVersion"], "local-pdf/1:tesseract")
            self.assertEqual(api.DocumentsAPI.http(path + "/index-status")[2]["state"], "NotApplicable")
            self.assertEqual(self.calls(local["id"]), [])
        encrypted = (FIXTURES / "encrypted-pdf-password.pdf").read_bytes()
        status, _, local = self.submit(encrypted, "application/pdf", spur=False)
        self.assertEqual(status, 202)
        failed = wait_state(local["id"], "Failed", 1, 30)
        self.assertEqual(failed["failureCode"], "document_not_renderable")
        self.assertEqual(self.calls(local["id"]), [])
        office_files = [office(ext) for ext in ("xlsx", "docx", "pptx")]
        for data, media in [(incremental_pdf(), "application/pdf"), (PNG, "image/png"), (JPEG, "image/jpeg"),
                            (b"Local notice,notes", "text/csv"), (b"Plain notice", "text/plain"),
                            *[(data, media) for _, media, data, _ in office_files]]:
            with self.subTest(media=media):
                key = str(uuid.uuid4())
                status, _, receipt = self.submit(data, media, key=key)
                self.assertEqual(status, 202, receipt)
                doc = receipt["id"]
                wait_state(doc, "Completed", 1, 30)
                self.assertEqual(self.submit(data, media, key=key)[2], receipt)
                self.assertEqual(self.submit(data, media, spur=False, key=key)[0], 409)
                self.assertEqual(self.calls(doc), [1])
                if media == XLSX:
                    result = api.DocumentsAPI.http("/api/documents/" + doc + "/result")[2]
                    self.assertNotIn("workbook", result)
                    self.assertEqual([(f["method"], f["locator"]) for f in result["fragments"]],
                                     [("ocr", {"kind": "page", "page": 1})])
        self.assertEqual(self.submit(JPEG, "image/jpeg", spur=False)[0], 415)
        self.assertEqual(self.submit(office("docx")[2], office("docx")[1], spur=False)[0], 415)

    def test_admission_rejections(self):
        """Malformed framing, wrong MIME, unsupported files and configured size fail before queueing."""
        before = api.sql("SELECT count(*) FROM document_jobs;")
        source = office("xlsx")[2]
        macro_marker = rewrite_package(source, {"xl/vbaProject.bin": b"Inert placeholder; no macro bytes."})
        mislabeled_package = rewrite_package(source, {"xl/workbook.xml": "<note>Not a workbook.</note>"})
        ordinary_zip = io.BytesIO()
        with zipfile.ZipFile(ordinary_zip, "w") as archive:
            archive.writestr("readme.txt", "Not an Office package.")
        for data, media, expected in [(b"", "text/csv", 400), (PNG, "image/jpeg", 415),
                                       (ordinary_zip.getvalue(), XLSX, 415), (source[:-20], XLSX, 415),
                                       (macro_marker, XLSX, 415), (mislabeled_package, XLSX, 415), (pdf(1)[:-10], "application/pdf", 415),
                                       (bytes(1048577), "image/png", 413)]:
            with self.subTest(media=media, expected=expected):
                status, _, problem = self.submit(data, media)
                self.assertEqual(status, expected, problem)
                self.assertNotIn("id", problem)
        self.assertEqual(api.sql("SELECT count(*) FROM document_jobs;"), before)

    def test_async_failures_never_call_reader(self):
        """Require terminal receipts and zero calls for rejected parser, pixel, page or Office preflights."""
        formula = office("xlsx", '<row r="1"><c r="A1"><f>1+1</f><v>2</v></c></row>')[2]
        sheet = "xl/worksheets/sheet1.xml"
        relationship = """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
            <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image"
                          Target="https://example.invalid/static.png" TargetMode="External"/>
            </Relationships>"""
        base = office("xlsx")[2]
        linked = rewrite_package(base, {"xl/worksheets/_rels/sheet1.xml.rels": relationship})
        for data in (formula, linked):
            status, _, native = self.submit(data, XLSX, spur=False)
            self.assertEqual(status, 202)
            wait_state(native["id"], "Completed", 1, 30)
            self.assertEqual(self.calls(native["id"]), [])
        for label, data, media, code in [
            ("password-protected PDF", (FIXTURES / "encrypted-pdf-password.pdf").read_bytes(), "application/pdf", "document_not_renderable"),
            ("owner-encrypted PDF", (FIXTURES / "encrypted-pdf-owner.pdf").read_bytes(), "application/pdf", "document_not_renderable"),
            ("PDF over printed page limit", pdf(21), "application/pdf", "too_many_pages"),
            ("truncated PNG", PNG[:24], "image/png", "document_not_renderable"),
            ("incomplete PNG terminator", PNG[:-1], "image/png", "document_not_renderable"),
            ("truncated JPEG", JPEG[:-12], "image/jpeg", "document_not_renderable"),
            ("valid PNG over pixel limit", gray_png(5000, 4001), "image/png", "document_not_renderable"),
            ("incomplete worksheet XML", rewrite_package(base, {sheet: "<worksheet>"}), XLSX, "document_not_renderable"),
            ("cached formula", formula, XLSX, "document_not_renderable"),
            ("external relationship", linked, XLSX, "document_not_renderable"),
        ]:
            with self.subTest(label=label):
                status, _, receipt = self.submit(data, media)
                self.assertEqual(status, 202, receipt)
                doc = receipt["id"]
                self.assertEqual(wait_state(doc, "Failed", 1, 30)["failureCode"], code)
                self.assertEqual(api.DocumentsAPI.http("/api/documents/" + doc + "/result")[0], 409)
                self.assertEqual(self.calls(doc), [])


if __name__ == "__main__":
    unittest.main(verbosity=2)
