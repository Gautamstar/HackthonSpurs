"""Opt-in paid SPUR vision test against a disposable loopback PR stack; only invented PDFs are sent."""
import io
import os
import re
import time
import unittest
import uuid
from urllib.parse import urlsplit

from PIL import Image, ImageDraw, ImageFont
from playwright.sync_api import expect, sync_playwright

from product_proof_browser import review_row, signed_page
from workspace_client import api_json, session


def sample(part, code):
    """Draw the invented part and code in one physical table row, without text delimiters or hidden OCR."""
    img = Image.new("RGB", (800, 390), "white")
    draw = ImageDraw.Draw(img)
    font = ImageFont.load_default(size=30)
    draw.text((45, 36), "Test supplier invoice", fill="black", font=font)
    for y in (140, 210, 280):
        draw.line((35, y, 750, y), fill="black", width=2)
    for x in (35, 260, 530, 750):
        draw.line((x, 140, x, 280), fill="black", width=2)
    labels = ("Part number", "HTS") if code == "7318.15" else ("Item", "HS Code")
    for x, label, value in ((48, labels[0], part), (273, "Description", "Test washer"), (543, labels[1], code)):
        draw.text((x, 155), label, fill="black", font=font)
        draw.text((x, 226), value, fill="black", font=font)
    result = io.BytesIO()
    img.save(result, format="PDF", resolution=120)
    return result.getvalue()


@unittest.skipUnless(os.getenv("SPURS_LIVE_OCR_PROOF") == "1", "explicit paid provider opt-in required")
class LiveProductProof(unittest.TestCase):
    def api(self, path, data=None):
        """Call a loopback workspace endpoint with this test administrator session."""
        status, _, body = api_json(self.base, path, data=data, cookie=self.cookie)
        self.assertEqual(status, 200, (path, status))
        return body

    def upload(self, page, part, code):
        """Submit a synthetic PDF through the unified upload action and wait for its actual reader publication."""
        page.goto(self.base + "/#/documents")
        page.locator('input[type="file"]').first.set_input_files(dict(
            name=f"synthetic-{code}.pdf", mimeType="application/pdf", buffer=sample(part, code)))
        with page.expect_response(lambda r: r.request.method == "POST" and r.url.endswith("/api/documents")) as sent:
            page.get_by_role("button", name="Upload and process", exact=True).click()
        self.assertEqual(sent.value.status, 202)
        self.assertEqual(sent.value.request.headers.get("x-ocr-provider"), "spur")
        doc = str(uuid.UUID(sent.value.json()["id"]))
        route = "/api/documents/" + doc
        deadline = time.monotonic() + 320
        while time.monotonic() < deadline:
            receipt = self.api(route)
            self.assertNotEqual(receipt["state"], "Failed", receipt.get("failureCode"))
            if receipt["state"] == "Completed":
                break
            time.sleep(2)
        else:
            self.fail("Live OCR timed out")
        fragments = self.api(route + "/result")["fragments"]
        self.assertTrue(fragments and all(f["method"] == "ocr" for f in fragments))
        return doc, self.api(route + "/reviews"), fragments

    def test_reviewed_pdf_rows_create_conflict(self):
        """Require two cited, reviewed PDF rows for one invented part to produce a visible private conflict."""
        self.base = os.environ["SPURS_LIVE_PROOF_URL"].rstrip("/")
        target = urlsplit(self.base)
        self.assertTrue(target.scheme == "http" and target.hostname == "127.0.0.1" and target.port
                        and not (target.username or target.password or target.path or target.query or target.fragment))
        self.cookie = session(self.base, "demo.admin", os.environ["SPURS_LIVE_ADMIN_PASSWORD"])
        part = "QA-7" + uuid.uuid4().hex[:5].upper()
        line = self.api("/api/product-lines", dict(operationId=str(uuid.uuid4()), reason="Invented reference",
                        identity=dict(productId="QA-PRODUCT", lineId="QA-LINE", partId=part)))
        path = "/api/product-lines/" + line["id"]

        def check_count(n):
            """Validate the status and reviewed source count for the current HS comparison."""
            hs = next(c for c in self.api(path)["comparisons"] if c["field"] == "suggestedHs")
            self.assertEqual((hs["status"], len(hs["sources"])), ("conflict" if n == 2 else "insufficient", n))

        with sync_playwright() as pw:
            browser = pw.chromium.launch(channel=os.getenv("SPURS_BROWSER_CHANNEL"))
            page = signed_page(browser, self.base, self.cookie)
            codes = ("7318.15", "7326.90")
            readings = [self.upload(page, part, code) for code in codes]
            check_count(0)
            for n, (code, (doc, review, fragments)) in enumerate(zip(codes, readings), 1):
                transcript = " ".join(f["text"] for f in fragments)
                rows = [i for i in review["items"] if i["source"].get("rowContext")]
                parts = [i for i in rows if i["source"]["field"] == "partId" and i["source"]["normalizedValue"] == part]
                self.assertFalse(review.get("extensionOmitted"))
                self.assertEqual(len(parts), 1, f"No unique cited part; review={len(review['items'])}; "
                                 f"part in transcript={part in transcript}; HS in transcript={code in transcript}")
                anchor = parts[0]["source"]["rowContext"]
                values = [i for i in rows if i["source"]["rowContext"] == anchor and i["source"]["field"] == "suggestedHs"]
                self.assertEqual(len(values), 1)
                self.assertEqual(re.sub(r"\D", "", values[0]["source"]["normalizedValue"]), code.replace(".", ""))
                chosen = dict(partId=parts[0], suggestedHs=values[0])
                for item in chosen.values():
                    self.assertEqual(item["source"]["status"], "candidate")
                    self.assertTrue(any(c["excerpt"] and c["locator"].get("page") == 1 for c in item["source"]["evidence"]))
                review_row(page, self.base, doc, chosen)
                check_count(n - 1)
                self.api(path + "/links", dict(operationId=str(uuid.uuid4()), uniquePartHsOnly=True,
                         reason="Verified printed row", source=dict(documentId=doc, assertions=[
                             dict(assertionId=i["assertionId"], version=1) for i in chosen.values()])))
                check_count(n)
            page.goto(self.base + "/#/products/line/" + line["id"])
            expect(page.locator('[data-product-field="suggestedHs"]')).to_contain_text("Conflicting reviewed values")
            browser.close()


if __name__ == "__main__":
    unittest.main()
