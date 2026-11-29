"""Validate receipt-specific draft controls and buyer link binding without live data or external services."""
import os
import unittest
from urllib.parse import parse_qs, urlsplit
from playwright.sync_api import expect, sync_playwright
from fiche_articles_fixture import BASE, DOC, InvoiceArticleFixture


class ReceiptPassportFixture(InvoiceArticleFixture):
    """Serve one receipt and simulate an empty result, wrong document, or stale projection independently."""

    def respond(self, route):
        """Enforce the receipt scope for the passport material page before returning a synthetic result."""
        url = urlsplit(route.request.url)
        if url.path.endswith("/evidence/materials") and parse_qs(url.query).get("limit") == ["25"]:
            assert parse_qs(url.query) == dict(documentId=[DOC], sort=["newest"], limit=["25"])
            _, typed = self.invoice_rows()
            typed["fields"].append(dict(field="lotId", literal="SYN-LOT-014", normalized="SYN-LOT-014", unit=None,
                                         status="candidate", evidence=[dict(locator=dict(kind="page", page=1, line=9),
                                                                            excerpt="SYN-LOT-014", cellSource=None)]))
            if self.mismatch in ("confirmed", "suggestion"):
                key = "documentConfirmedHs" if self.mismatch == "confirmed" else "suggestedHs"
                typed["fields"].append(dict(field=key, literal="7326.90", normalized="7326.90", unit=None,
                    status="candidate", evidence=[dict(locator=dict(kind="page", page=1, line=line), excerpt=text, cellSource=None)
                    for line, text in [(4, "7326.90"), (3, "Confirmed HS code" if key == "documentConfirmedHs" else "HS code")]]))
            if self.mismatch == "foreign":
                typed["documentId"] = "99999999-9999-4999-8999-999999999999"
            if self.mismatch == "stale":
                typed["projectionVersion"] = 99
            return route.fulfill(json=dict(items=[] if self.mismatch == "empty" else [typed], nextCursor=None))
        return super().respond(route)


class ReceiptPassportUi(unittest.TestCase):
    """Check private draft controls, selection-bound QR links, and failure modes."""

    def test_passport_scope(self):
        """Reject reader access, hide the QR without cited materials, and fail closed on a stale or foreign item."""
        with sync_playwright() as pw:
            browser = pw.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
            for mode in ("empty", "foreign", "stale", "reader"):
                with self.subTest(mode=mode):
                    context = browser.new_context(locale="en-US")
                    stub = ReceiptPassportFixture(mode)
                    stub.role = "reader" if mode == "reader" else "admin"
                    context.route("**/*", stub.respond)
                    page = context.new_page()
                    page.goto(f"{BASE}/#/passports/{DOC}")
                    if mode == "reader":
                        expect(page.get_by_role("alert")).to_contain_text("requires an administrator")
                    elif mode in ("stale", "foreign"):
                        expect(page.get_by_role("alert")).to_be_visible()
                    else:
                        expect(page.get_by_text("No cited materials on this page.", exact=False)).to_be_visible()
                    expect(page.locator("[data-private-passport-qr]")).to_have_count(0)
                    expect(page.get_by_role("heading", name="PART-294")).to_have_count(0)
                    context.close()
            browser.close()

    def test_classification_only_for_document_confirmed_code(self):
        """Do not show an empty section or promote a suggestion; honor the buyer's selection."""
        with sync_playwright() as pw:
            browser = pw.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
            title = "HS classification confirmed in the document"
            for mode in ("confirmed", "suggestion", None):
                context = browser.new_context(locale="en-US")
                stub = ReceiptPassportFixture(mode)
                stub.role = "admin"
                context.route("**/*", stub.respond)
                page = context.new_page()
                page.goto(f"{BASE}/#/passports/{DOC}")
                expect(page.get_by_role("heading", level=2, name="PART-294")).to_be_visible()
                heading = page.get_by_role("heading", name=title, exact=True)
                expect(heading).to_have_count(2 if mode == "confirmed" else 0)
                if mode == "confirmed":
                    preview = page.locator("[data-receipt-buyer-sheet]")
                    expect(preview).to_contain_text("7326.90")
                    page.get_by_role("switch", name="HS code", exact=True).uncheck()
                    expect(preview.get_by_role("heading", name=title)).to_have_count(0)
                context.close()
            browser.close()

    def test_preview_switches_qr_and_reload(self):
        """Preview a selected subset, open it with the private link, and never leak a disabled field after reload."""
        with sync_playwright() as pw:
            browser = pw.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
            context = browser.new_context(locale="en-US", color_scheme="dark", viewport={"width": 1440, "height": 900})
            stub = ReceiptPassportFixture(None)
            stub.role = "admin"
            context.route("**/*", stub.respond)
            page = context.new_page()
            page.goto(f"{BASE}/#/passports/{DOC}")
            expect(page.get_by_role("heading", name="PART-294", exact=True, level=2)).to_be_visible()
            preview = page.locator("[data-receipt-buyer-sheet]")
            qr = page.locator("[data-private-passport-qr]")
            link = qr.get_by_role("link", name="Open private buyer view")
            expect(preview.get_by_role("heading", name="Lots on this document")).to_be_visible()
            expect(preview).to_contain_text("SYN-LOT-014")
            expect(preview).to_contain_text("CAD 25.00")
            expect(page.locator("main")).not_to_contain_text("Read from document · not verified")
            expect(page.locator(".share__meta a").first).to_be_visible()
            expect(preview.locator(".pp__source").first).to_be_visible()
            expect(qr.locator("svg")).to_be_visible()
            heading_box = page.locator(".receipt-ps > .ps__head").bounding_box()
            qr_box = qr.bounding_box()
            self.assertLessEqual(heading_box["x"] + heading_box["width"], qr_box["x"])
            self.assertLess(heading_box["y"], qr_box["y"] + qr_box["height"])
            controls = page.locator(".ps__controls")
            buyer_panel = page.locator(".ps__preview")
            for width in (1440, 1100, 1024):
                page.set_viewport_size({"width": width, "height": 900})
                left, right = controls.bounding_box(), buyer_panel.bounding_box()
                self.assertAlmostEqual(left["y"], right["y"], delta=1)
                self.assertGreater(right["x"], left["x"] + left["width"])
                self.assertLessEqual(right["x"] + right["width"], width + 1)
            first_switch = page.get_by_role("switch").first
            self.assertLess(qr.bounding_box()["y"], first_switch.bounding_box()["y"])
            expect(qr.locator("svg")).to_be_in_viewport(ratio=0.99)
            original = link.get_attribute("href")
            page.get_by_role("switch", name="Unit cost").press("Space")
            expect(preview).not_to_contain_text("CAD 25.00")
            expect(link).not_to_have_attribute("href", original)
            new_link = link.get_attribute("href")
            self.assertNotEqual(original, new_link)
            self.assertTrue(new_link.startswith(f"{BASE}/#/passports/{DOC}?view=buyer&"))
            self.assertNotIn("SYN-LOT-014", new_link)
            self.assertNotIn("PART-294", new_link)
            expect(qr.locator("svg")).to_be_visible()
            with page.expect_popup() as popup:
                link.click()
            buyer = popup.value
            expect(buyer.locator("[data-receipt-buyer-sheet]")).to_contain_text("SYN-LOT-014")
            expect(buyer.locator("[data-receipt-buyer-sheet]")).not_to_contain_text("CAD 25.00")
            buyer.reload()
            expect(buyer.locator("[data-receipt-buyer-sheet]")).to_contain_text("SYN-LOT-014")
            expect(buyer.locator("[data-receipt-buyer-sheet]")).not_to_contain_text("CAD 25.00")
            buyer.goto(new_link[:-1] + ("a" if new_link[-1] != "a" else "b"))
            expect(buyer.get_by_role("alert")).to_contain_text("no longer matches")
            expect(buyer.locator("[data-receipt-buyer-sheet]")).to_have_count(0)
            page.set_viewport_size({"width": 390, "height": 844})
            self.assertLessEqual(page.evaluate("document.documentElement.scrollWidth"), 390)
            left, right = controls.bounding_box(), buyer_panel.bounding_box()
            self.assertGreater(right["y"], left["y"] + left["height"])
            self.assertAlmostEqual(left["width"], right["width"], delta=1)
            context.close()
            browser.close()
