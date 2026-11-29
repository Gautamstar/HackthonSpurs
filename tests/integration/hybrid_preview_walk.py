"""Capture a read-only local walkthrough of the two invented review workbooks, with no external traffic."""
import argparse
from pathlib import Path
from urllib.parse import urlsplit
from uuid import UUID

from playwright.sync_api import expect, sync_playwright

from product_proof_fixture import login
from value_tracker_fixture import PRODUCT


def capture(base, bom, source, output):
    """Use the published synthetic account only on loopback; refuse HTTP writes in the browser."""
    address = urlsplit(base)
    if address.scheme != "http" or address.hostname != "127.0.0.1" or address.path or address.query:
        raise ValueError("Use the exact local HTTP origin")
    name, value = login(base).split("=", 1)
    output.mkdir(parents=True, exist_ok=True)
    tracker = f"products/tracker?bomReceiptId={bom}&productKey={PRODUCT}&revision=B"
    with sync_playwright() as driver:
        browser = driver.chromium.launch(channel="chrome")
        context = browser.new_context(viewport={"width": 1440, "height": 900}, locale="en-US",
                                      color_scheme="light", service_workers="block")
        context.add_cookies([dict(name=name, value=value, url=base, httpOnly=True)])
        context.route("**/*", lambda r: r.continue_() if r.request.method == "GET" and
                      urlsplit(r.request.url).netloc == address.netloc else r.abort())
        page = context.new_page()
        for label, path, ready in [
                ("workspace", "workspace", ".hybrid-pending a"),
                ("documents", "documents", f"a[data-receipt-id='{source}']"),
                ("review", f"review/{source}", ".field__actions > button"),
                ("tracker", tracker, ".tracker-metrics--headline dd")]:
            page.goto(base + "/#/" + path)
            page.locator(ready).first.wait_for()
            page.screenshot(path=output / f"local-{label}.png", animations="disabled")
        expect(page.locator(".tracker-metrics--headline dd")).to_have_text(["0%", "0%", "100%"])
        page.set_viewport_size({"width": 390, "height": 844})
        action = page.locator(".tracker-priority a")
        rect = action.bounding_box()
        assert rect["y"] + rect["height"] <= 844
        print("Mobile CTA bottom:", round(rect["y"] + rect["height"]), "of 844 CSS px")
        page.screenshot(path=output / "local-tracker-mobile.png", animations="disabled")
        action.click()
        expect(page).to_have_url(base + "/#/products/lines")
        expect(page.locator("main a.btn--primary[href*=tracker]")).to_have_count(0)
        page.screenshot(path=output / "local-lines-mobile.png", animations="disabled")
        page.goto(base + "/#/review/" + str(source))
        page.locator(".field__actions > button").first.wait_for()
        page.locator(".review-field-picker .doc-btn").first.wait_for(state="attached")
        picker = page.locator(".review-field-picker > summary")
        picker.focus()
        page.keyboard.press("Enter")
        page.keyboard.press("Tab")
        active = page.locator(".review-field-picker .doc-btn").first
        expect(active).to_be_focused()
        page.keyboard.press("Enter")
        expect(page.locator(".receipt-review__citations a").first).to_be_visible()
        picker.focus()
        page.keyboard.press("Enter")
        page.screenshot(path=output / "local-review-mobile.png", animations="disabled")
        page.set_viewport_size({"width": 1280, "height": 900})
        for path in ("workspace", "documents", tracker, f"review/{source}"):
            page.goto(base + "/#/" + path)
            expect(page.locator("#main h1").first).to_be_visible()
            page.evaluate("document.documentElement.style.zoom = '200%'")
            assert page.evaluate("document.documentElement.scrollWidth <= innerWidth"), path
        print("Mobile Review keyboard selection and 200% CSS zoom geometry passed on four routes.")
        browser.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("base")
    parser.add_argument("bom", type=UUID)
    parser.add_argument("source", type=UUID)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    capture(args.base, args.bom, args.source, args.output)
