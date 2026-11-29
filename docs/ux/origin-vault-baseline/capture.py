"""Capture the real c0ab391 product with the independently annotated S0 sources."""
from contextlib import ExitStack
from pathlib import Path
import json
import os
import re
import sys
import time
from urllib.parse import urlsplit
import uuid

from playwright.sync_api import expect, sync_playwright

sys.path.insert(0, "tests/integration")
from document_fixtures import form
from product_proof_fixture import login, workspace
from workspace_client import api_json, call, REQUEST_HEADER

MIME = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
OUT = Path(".local/ux-capture")
BOM = "invented-multi-bom.xlsx"
CERT = "invented-scoped-declaration.xlsx"
AMBIGUOUS = "invented-ambiguous.xlsx"
SCAN = "invented-ambiguous-scan.pdf"
ORDER = (BOM, CERT, AMBIGUOUS, SCAN)


def seed(base, originals):
    """Upload the frozen originals without altering their contents; wait for local workbook jobs only."""
    cookie, receipts = login(base), {}
    for name in ORDER:
        body, content_type = form([("file", name, "application/pdf" if name == SCAN else MIME,
                                    (originals / name).read_bytes())])
        status, _, result = call(base, "/api/documents", body, {
            "Cookie": cookie, "Content-Type": content_type, "Idempotency-Key": str(uuid.uuid4()), **REQUEST_HEADER})
        assert status == 202, (status, name)
        receipts[name] = result["id"]
    states = {}
    for name, receipt in receipts.items():
        for _ in range(120):
            status, _, result = api_json(base, "/api/documents/" + receipt, cookie=cookie)
            assert status == 200 and result["state"] != "Failed", (status, name)
            if name == SCAN or result["state"] == "Completed":
                states[name] = result["state"]
                break
            time.sleep(.25)
        else:
            raise AssertionError(f"Native reading did not finish: {name}")
    return receipts, states


def new_page(browser, viewport):
    """Create a fresh browser profile that can reach only the isolated loopback stack."""
    context = browser.new_context(viewport=viewport, locale="en-US", timezone_id="America/New_York",
                                  color_scheme="dark", reduced_motion="reduce", service_workers="block")
    context.route("**/*", lambda route: route.continue_()
                  if urlsplit(route.request.url).hostname == "127.0.0.1" else route.abort())
    return context.new_page()


def sign_in(page, base, reader=False):
    """Use the visible form with the already published disposable fixture account."""
    page.goto(base + "/")
    expect(page.get_by_role("heading", name="Sign in")).to_be_visible()
    page.get_by_label("Username", exact=True).fill("demo.lector" if reader else "demo.admin")
    kind = "READER" if reader else "ADMIN"
    page.get_by_label("Password", exact=True).fill(os.environ["ORIGIN_VAULT_DEMO_" + kind])
    page.get_by_role("button", name="Sign in", exact=True).click()
    expect(page.get_by_role("heading", name="Product lines", exact=True)).to_be_visible()
    expect(page.get_by_text("No product lines are shown on this page.", exact=True)).to_be_visible()


def shot(page, name):
    """Save the exact settled viewport plus its accessibility tree for inspection before handoff."""
    page.screenshot(path=OUT / f"{name}.png", animations="disabled")
    (OUT / f"{name}.txt").write_text(page.locator("body").aria_snapshot(), encoding="utf-8")


def nav(page, label):
    """Activate the named link from the persistent sidebar rather than injecting a route."""
    page.locator("#sidebar").get_by_role("link", name=label, exact=True).click()


def identify_bom(page, receipts):
    """Inspect visible workbook inventory links in order; use receipt mapping only to verify outcome."""
    links = page.get_by_role("region", name="Document inventory").get_by_role("link", name=re.compile("^XLSX"))
    expect(links).to_have_count(3)
    inspected = []
    for index in range(links.count()):
        link = links.nth(index)
        receipt = (link.get_attribute("href") or "").split("/")[-1]
        link.click()
        expect(page.get_by_role("heading", name="Native workbook evidence")).to_be_visible()
        inspected.append(next(name for name, key in receipts.items() if key == receipt))
        if page.get_by_text(re.compile("SYNTH-ROTOR-01 Invented rotor")).count():
            break
        page.go_back()
        expect(links).to_have_count(3)
    assert inspected[-1] == BOM, inspected
    return inspected


def desktop_audit(page, base, receipts):
    """Observe A–F in the product; report failures rather than counting diagnostic locators as user choices."""
    sign_in(page, base)
    page.keyboard.press("Tab")
    focused = page.evaluate("document.activeElement?.textContent?.trim()")
    shot(page, "01-sign-in-landing-dark")
    nav(page, "Documents")
    inventory = page.get_by_role("region", name="Document inventory")
    expect(inventory.get_by_role("link", name=re.compile("^PDF"))).to_have_count(1)
    expect(inventory.get_by_text(re.compile("^Fields on the first review page"))).to_be_visible()
    labels = inventory.locator("a[data-receipt-id]").all_inner_texts()
    shot(page, "02-documents-inventory-dark")
    inspected = identify_bom(page, receipts)
    shot(page, "03-native-reading-dark")
    reading_links = page.locator("main a").all_inner_texts()
    nav(page, "Products")
    page.get_by_role("link", name="Open value tracker", exact=True).click()
    buttons = page.get_by_role("region", name="Document inventory").get_by_role("button", name=re.compile("^XLSX"))
    expect(buttons).to_have_count(3)
    shot(page, "04-workbook-reselection-dark")
    # Diagnostic bypass, not counted as a discovered selection: the three labels give no business identity.
    buttons.locator(f"xpath=self::*[@data-receipt-id='{receipts[BOM]}']").click()
    scope = page.get_by_role("combobox", name="Product / revision", exact=True)
    expect(page.get_by_role("heading", name="Product scope", exact=True)).to_be_visible()
    expect(scope.locator("option")).to_have_count(3)
    shot(page, "04b-scope-options-dark")
    scopes = scope.locator("option").all_inner_texts()[1:]
    scope.select_option(label=next(label for label in scopes if "SYNTH-ROTOR-01" in label))
    page.get_by_role("button", name="Run value tracker", exact=True).click()
    expect(page.get_by_role("heading", name=re.compile("Highest-value origin gap"))).to_be_visible()
    shot(page, "05-tracker-coverage-dark")
    main = page.locator("main")
    counts = main.get_by_role("heading", level=2).all_inner_texts()
    before = main.get_by_role("region", name="Material-value coverage", exact=True)
    coverage = before.inner_text() if before.count() else main.locator("#tracker-coverage").locator("..").inner_text()
    source = main.get_by_role("link", name=re.compile(r"^Open BOM row citation:.* A4$")).first
    source.scroll_into_view_if_needed()
    source.click()

    cited = main.get_by_role("table", name="Stored values in SYNTH-ROTOR-01").locator('[data-reading-cell="A4"]')
    expect(cited).to_be_focused()
    focused_cell = page.evaluate("document.activeElement?.getAttribute('data-reading-cell')")
    shot(page, "05b-focused-bom-source-dark")
    page.go_back()
    expect(page.get_by_role("heading", name=re.compile("Highest-value origin gap"))).to_be_visible()
    returned_to = page.evaluate("document.activeElement?.id")
    # Targeted diagnostics, not the discovery path: verify exact declaration and unfinished receipt displays.
    page.goto(base + "/#/documents/" + receipts[CERT])
    expect(page.get_by_role("heading", name="Native workbook evidence")).to_be_visible()
    cert_reading = main.get_by_role("link").all_inner_texts()
    shot(page, "06-declaration-reading-dark")
    page.goto(base + "/#/documents/" + receipts[AMBIGUOUS])
    expect(page.get_by_role("heading", name="Native workbook evidence")).to_be_visible()
    page.get_by_role("link", name="Review this receipt", exact=True).click()
    queue = page.get_by_role("region", name="Source assertions")
    options = queue.locator("[data-assertion-id] a")
    expect(options.first).to_be_visible()
    options.nth(1).click()
    unfinished = urlsplit(page.url).fragment
    shot(page, "07-unfinished-review-dark")
    nav(page, "Workspace")
    resume_in_session = main.get_by_role("link", name=re.compile("^Reopen")).all_inner_texts()
    page.get_by_role("button", name="Sign out", exact=True).click()
    expect(page.get_by_role("heading", name="Sign in")).to_be_visible()
    sign_in(page, base)
    nav(page, "Workspace")
    expect(page.get_by_role("link", name="All documents", exact=True)).to_be_visible()
    resume_after_login = main.get_by_role("link", name=re.compile("^Reopen")).all_inner_texts()
    shot(page, "08-workspace-after-sign-in-dark")
    return [labels, inspected, reading_links, scopes, counts, coverage, focused, focused_cell,
            returned_to, cert_reading, bool(unfinished), resume_in_session, resume_after_login]


def mobile_audit(page, base):
    """Inspect reader access, light-mode reflow and visible named controls at 390 CSS pixels."""
    sign_in(page, base, reader=True)
    page.get_by_role("button", name="Switch to light theme", exact=True).click()
    shot(page, "09-mobile-reader-light")
    return page.evaluate("({width:innerWidth, scrollWidth:document.documentElement.scrollWidth})")


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    with ExitStack() as stack, sync_playwright() as playwright:
        base, _ = workspace(stack.callback)
        receipts, states = seed(base, Path(sys.argv[1]))
        browser = playwright.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL", "chrome"))
        desktop = desktop_audit(new_page(browser, {"width": 1280, "height": 800}), base, receipts)
        mobile = mobile_audit(new_page(browser, {"width": 390, "height": 844}), base)
        (OUT / "observed.json").write_text(json.dumps(dict(states=states, desktop=desktop, mobile=mobile), indent=2),
                                           encoding="utf-8")
        browser.close()
