"""Exercise the Hybrid journey against disposable HTTP, PostgreSQL and the native worker only."""
import os
import time
import unittest

from playwright.sync_api import expect, sync_playwright

from product_proof_fixture import login, workspace
from value_tracker_fixture import bom, upload
from workspace_client import api_json


class HybridJourney(unittest.TestCase):
    def test_local_journey_and_keyboard(self):
        """Use real receipt inventory, source, revision and role; never send a document outside the stack."""
        base, _ = workspace(self.addCleanup)
        admin = login(base)
        with sync_playwright() as pw:
            browser = pw.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
            ctx = browser.new_context(locale="en-US", viewport={"width": 1280, "height": 900})
            name, value = admin.split("=", 1)
            ctx.add_cookies([dict(name=name, value=value, url=base, httpOnly=True)])
            page = ctx.new_page()
            page.goto(base + "/#/workspace")
            expect(page.locator("#main")).to_contain_text("No receipts are shown")
            receipt = upload(base, admin, "invented-bom.xlsx", bom("B"))
            for _ in range(120):
                if api_json(base, f"/api/documents/{receipt}", cookie=admin)[2]["state"] == "Completed":
                    break
                time.sleep(.25)
            page.goto(base + "/#/documents")
            row = page.locator(f"li:has([data-receipt-id='{receipt}'])")
            row.locator("a[href^='#/review']").click()
            expect(page.locator(".receipt-review__citations a").first).to_be_visible()
            choices = page.locator(".field__actions > button")
            expect(choices).to_have_count(4)
            self.assertEqual(set(choices.evaluate_all("bs => bs.map(b => b.className)")), {"btn"})
            page.goto(base + "/#/products")
            page.locator("a.btn--primary[href*='tracker']").click()
            page.locator(f"button[data-receipt-id='{receipt}']").click()
            page.get_by_role("button", name="Run value tracker").click()
            expect(page.locator(".tracker-metrics--headline dd")).to_have_text(["0%", "0%", "100%"])
            expect(page.locator(".tracker-priority")).to_contain_text("SYN-RAIL")
            address = page.url
            page.locator(".tracker-priority a").click()
            expect(page).to_have_url(base + "/#/products/lines")
            expect(page.locator("main a.btn--primary[href*=tracker]")).to_have_count(0)
            expect(page.locator("main button.btn--primary")).to_be_visible()
            page.goto(base + "/#/workspace")
            page.locator("a.btn--primary").click()
            expect(page).to_have_url(address)
            print("Product tracker: cold 3 explicit actions; same-session reopen 1; inventory row to Review 1.")
            page.set_viewport_size({"width": 320, "height": 800})
            menu = page.locator(".topbar__menu")
            menu.focus()
            page.keyboard.press("Enter")
            expect(page.get_by_role("dialog")).to_be_visible()
            self.assertTrue(page.locator("main").evaluate("el => el.inert"))
            close = page.locator(".sidebar-close")
            close.focus()
            page.keyboard.press("Shift+Tab")
            page.keyboard.press("Tab")
            expect(close).to_be_focused()
            page.keyboard.press("Escape")
            expect(menu).to_be_focused()
            expect(page.locator("#sidebar")).to_be_hidden()
            self.assertTrue(page.evaluate("document.documentElement.scrollWidth <= innerWidth"))
            ctx.close()
            browser.close()


if __name__ == "__main__":
    unittest.main()
