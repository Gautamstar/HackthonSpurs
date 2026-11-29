"""Check that only an exact cited OCR line can disambiguate a unitless private passport quantity."""
import hashlib
import json
import os
import unittest
from urllib.parse import urlsplit

from playwright.sync_api import expect, sync_playwright
from fiche_articles_fixture import BASE, DOC, OBS, InvoiceArticleFixture


class LineQuantityFixture(InvoiceArticleFixture):
    """Serve a saved synthetic OCR table, material and immutable fingerprint without accepting writes."""

    def __init__(self, mode):
        """Vary one fact in the hypothetical receipt for each positive or negative mode."""
        super().__init__()
        self.role = "admin"
        self.mode = mode
        self.total = "4,750.00" if mode != "mismatch" else "4,750.01"
        self.header = "Subtotal (USD)" if mode == "subtotal" else "Total (CAD)" if mode == "currency" else "Total (USD)"
        self.line = "| PART-294 | Fixture plate | 2,500 | 1.90 | " + self.total + " |"
        table = ["| Item | Description | Qty | Unit Price (USD) | " + self.header + " |",
                 "|-----|-----|-----|-----|-----|", self.line]
        if mode == "other_line":
            table[2] = table[2].replace("4,750.00", "0.00")
            table.append(self.line.replace("PART-294", "PART-295"))
        self.body = json.dumps(dict(documentId=DOC, version="1", readerVersion="fixture", warnings=[],
            fragments=[dict(method="ocr", locator=dict(kind="page", page=1), text="\n".join(table))]))
        self.fingerprint = "0"*64 if mode == "stale" else hashlib.sha256(self.body.encode()).hexdigest()

    def respond(self, route):
        """Return only the saved evidence; a different receipt, header, currency or total cannot authorize the quantity."""
        path = urlsplit(route.request.url).path
        if path == OBS:
            return route.fulfill(json=dict(documentId=DOC, status="partial", readingState="Completed",
                projectionVersion=1, mediaType="application/pdf", sourceFingerprint=self.fingerprint, items=[]))
        if path == "/api/documents/"+DOC+"/result":
            assert route.request.method == "GET"
            return route.fulfill(content_type="application/json", body=self.body)
        if path.endswith("/evidence/materials"):
            _, row = self.invoice_rows()
            loc = dict(kind="page", page=1, fragment=1, line=3)
            row.update(locator=loc, fields=[])
            for name, literal, header, unit in [("partId", "PART-294", "Item", None), ("quantity", "2,500", "Qty", None),
                                                ("unitCost", "1.90", "Unit Price (USD)", "USD")]:
                unresolved = name == "quantity"
                row["fields"].append(dict(field=name, literal=literal, normalized=None if unresolved else literal,
                    status="unresolved" if unresolved else "candidate", unit=unit,
                    evidence=[dict(locator=loc, excerpt=literal, cellSource=None),
                              dict(locator=loc | dict(line=1), excerpt=header, cellSource=None)]))
            return route.fulfill(json=dict(items=[row], nextCursor=None))
        return super().respond(route)


class PassportLineQuantityUi(unittest.TestCase):
    """Verify exact unitless reconciliation against a different price/quantity and fail-closed alternatives."""

    def test_proof_not_just_a_grouped_quantity(self):
        """Require same currency, same line and exact cents; reject subtotals and stale saved results."""
        with sync_playwright() as pw:
            browser = pw.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
            for mode in ("valid", "mismatch", "currency", "subtotal", "other_line", "stale"):
                with self.subTest(mode=mode):
                    page = browser.new_page(locale="en-US")
                    page.route("**/*", LineQuantityFixture(mode).respond)
                    page.goto(BASE+"/#/passports/"+DOC)
                    sheet = page.locator("[data-receipt-buyer-sheet]")
                    expect(sheet).to_be_visible()
                    quantity = sheet.locator(".pp__field").filter(has_text="Quantity")
                    if mode == "valid":
                        expect(quantity.locator(".pp__value")).to_have_text("2500")
                        expect(page.locator(".share").filter(has_text="Quantity")).to_contain_text("2,500")
                        page.get_by_role("switch", name="Quantity", exact=True).uncheck()
                    expect(quantity).to_have_count(0)
                    page.close()
            browser.close()
