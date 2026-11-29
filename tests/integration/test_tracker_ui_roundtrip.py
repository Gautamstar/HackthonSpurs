"""Drive scoped tracker journeys in the compiled UI against a synthetic private contract."""
import os
import re
import unittest
from pathlib import Path
from urllib.parse import parse_qs, urlsplit

from playwright.sync_api import expect, sync_playwright

from proof_case_browser_stub import DIST
from tracker_ui_browser_stub import BOM, CAPTURE, COSTING, FP, PARTS, TrackerUiStub, address, pin

PRIORITY = re.compile("Highest-value origin gap:")
ACTION = "Inspect material evidence for "
FALLBACK = "Inspect BOM details for "
QUOTE = "Synthetic website claim for inspection"


class TrackerUiRoundtrip(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Require the product build and launch an installed Chromium without using Compose."""
        assert (DIST / "index.html").is_file(), "Build the frontend before running this test."
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def open(self, role="reader", mobile=False, mode="normal", target=None):
        """Open the same private route in a clean read-only browser fixture context."""
        size = dict(width=390, height=844) if mobile else dict(width=1280, height=800)
        ctx = self.browser.new_context(locale="en-US", color_scheme="light" if mobile else "dark",
                                       timezone_id="America/Los_Angeles", viewport=size, service_workers="block")
        self.addCleanup(ctx.close)
        backend = TrackerUiStub(role)
        backend.mode = mode
        ctx.route("**/*", backend.respond)
        page = ctx.new_page()
        page.goto(target or address())
        return page, backend

    def capture(self, page, name):
        """Optionally keep a synthetic screenshot outside tracked files for visual inspection."""
        target = os.environ.get("TRACKER_VISUAL_DIR")
        if target:
            folder = Path(target)
            folder.mkdir(exist_ok=True, parents=True)
            page.screenshot(path=str(folder / f"{name}.png"), full_page=True, animations="disabled")

    def test_priority_and_citation_roundtrip_exact_optional_scope(self):
        """Expose exact documentary and potential uses, then restore the launcher with both optional sources."""
        page, api = self.open()
        priority = page.get_by_role("region", name=PRIORITY)
        button = priority.get_by_role("link", name=ACTION + "10 · SYN-FLANGE", exact=True)
        coverage = page.get_by_role("region", name="Material-value coverage", exact=True)
        expect(coverage.get_by_text("1,000 CAD").first).to_be_visible()
        expect(coverage.get_by_text("0%", exact=True)).to_have_count(2)
        expect(coverage.get_by_text("100%", exact=True)).to_be_visible()
        expect(coverage.locator("time[datetime='2026-11-29']")).to_have_text("Nov 29, 2026")
        expect(coverage.locator("time[datetime='2026-11-01']")).to_have_text("Nov 1, 2026")
        expect(coverage.get_by_role("link", name="Open Printed cost date citation: Fixture · A12")).to_be_visible()
        expect(page.get_by_text(QUOTE)).to_be_visible()
        self.capture(page, "tracker-desktop")
        button.press("Enter")
        expect(page.get_by_role("heading", level=1, name="SYN-FLANGE")).to_be_focused()
        expect(page.get_by_role("heading", name="Recorded links")).to_be_visible()
        expect(page.get_by_role("heading", name="Possible matches")).to_be_visible()
        expect(page.get_by_text("Synthetic website claim", exact=False)).to_have_count(0)
        expect(page.get_by_role("button", name="Save for later")).to_have_count(0)
        self.assertEqual(api.gets, [], "Never open or create a proof case on entry")
        source = page.get_by_role("link", name="Fixture · A4", exact=True)
        expect(source).to_have_count(1)
        source.press("Enter")
        expect(page.get_by_role("heading", name="Technical source reading")).to_be_visible()
        expect(page.locator("[data-reading-cell='A4']")).to_be_focused()
        expect(page.get_by_role("link", name="Back to business reading")).to_be_visible()
        page.get_by_role("link", name="Back to business reading").click()
        expect(page.get_by_role("heading", level=1, name="SYN-FLANGE")).to_be_visible()
        expect(source).to_be_focused()
        page.get_by_role("link", name="Back to value tracker").press("Enter")
        expect(button).to_be_focused()
        expect(page.get_by_text(QUOTE)).to_be_visible()
        restored = parse_qs(urlsplit(page.url).fragment.split("?")[1])
        for k, v in dict(bomReceiptId=BOM, costingReceiptId=COSTING, revision="R1", webReceiptId=CAPTURE, webLine="1:3").items():
            self.assertEqual(restored[k], [v])
        for call in api.observations:
            self.assertEqual(call["rowKey"], [pin(0)["rowKey"]])
            self.assertEqual(call["sourceFingerprint"], [FP])
            self.assertNotIn("costingReceiptId", call)
        for call in api.reads:
            self.assertNotIn("webReceiptId", call)
            self.assertNotIn("focusRow", call)
        self.assertEqual(api.writes, [])
        # Reject capture traffic; the pre-existing workspace font stylesheet is unrelated and blocked by the stub too.
        self.assertLessEqual(set(api.external), {("fonts.googleapis.com", "stylesheet", "GET"), ("fonts.gstatic.com", "font", "GET")})

    def test_current_priority_can_change_without_restoring_focus_to_a_different_material(self):
        """Restore the original row and show updated shares after an independent current proof change."""
        page, api = self.open()
        priority = page.get_by_role("region", name=PRIORITY)
        priority.get_by_role("link", name=ACTION + "10 · SYN-FLANGE", exact=True).press("Enter")
        expect(page.get_by_role("heading", level=1, name="SYN-FLANGE")).to_be_visible()
        api.linked = True
        page.get_by_role("link", name="Back to value tracker").press("Enter")
        table = page.get_by_role("table", name="Inputs (7)")
        expect(table.get_by_role("link", name=ACTION + "10 · SYN-FLANGE", exact=True)).to_be_focused()
        expect(priority.get_by_role("link", name=ACTION + "20 · SYN-SPACER", exact=True)).to_be_visible()
        expect(page.get_by_text("68.98%", exact=True)).to_have_count(2)
        expect(page.get_by_text("31.02%", exact=True)).to_be_visible()
        page.goto(address("R2", with_optional=False))
        expect(page.get_by_role("table", name="Inputs (1)")).to_be_visible()
        expect(page.get_by_text("120 CAD").first).to_be_visible()
        expect(page.get_by_text("68.98%", exact=True)).to_have_count(0)
        self.assertEqual(api.writes, [])

    def test_mobile_native_back_prefers_latest_row_over_earlier_explicit_return(self):
        """Preserve the latest row launcher while restoring a private long table at a 390 CSS-pixel width."""
        page, api = self.open(mobile=True)
        priority = page.get_by_role("region", name=PRIORITY)
        priority.get_by_role("link", name=ACTION + "10 · SYN-FLANGE", exact=True).click()
        page.get_by_role("link", name="Back to value tracker").click()
        table = page.get_by_role("table", name="Inputs (7)")
        expect(table.get_by_role("columnheader")).to_have_count(5)
        expect(table.get_by_role("rowheader")).to_have_count(7)
        expect(table.get_by_role("rowheader").nth(6)).to_contain_text(PARTS[6])
        row2 = table.get_by_role("link", name=ACTION + "20 · SYN-SPACER", exact=True)
        row2.click()
        expect(page.get_by_role("heading", level=1, name="SYN-SPACER")).to_be_visible()
        page.go_back()
        expect(row2).to_be_focused()
        expect(row2).to_be_in_viewport()
        expect(page.get_by_text(QUOTE)).to_be_visible()
        self.assertEqual(page.evaluate("document.documentElement.scrollWidth"), 390)
        self.capture(page, "tracker-mobile")
        self.assertEqual(api.writes, [])

    def test_changed_publication_never_resolves_the_same_key_to_another_row(self):
        """Fail closed against both a guarded read rejection and a mismatched successful legacy snapshot."""
        for server_guard in (False, True):
            with self.subTest(server_guard=server_guard):
                page, api = self.open(role="admin")
                button = page.get_by_role("region", name=PRIORITY).get_by_role("link", name=ACTION + "10 · SYN-FLANGE", exact=True)
                expect(button).to_be_visible()
                api.served_fingerprint = api.tracker_fingerprint = "4" * 64
                api.reject_old_pin = server_guard
                button.click()
                expect(page.get_by_role("alert")).to_be_visible()
                expect(page.get_by_role("heading", name="Replacement publication should not be shown")).to_have_count(0)
                expect(page.get_by_role("button", name="Save for later")).to_have_count(0)
                expect(page.get_by_role("link", name="Inspect evidence decisions")).to_have_count(0)
                self.assertEqual(api.observations[0]["sourceFingerprint"], [FP])
                self.assertEqual((api.writes, api.applicability_reads), ([], []))
                page.get_by_role("link", name="Back to value tracker").click()
                expect(page.get_by_role("heading", name=re.compile("SYN-ROTOR.*R1"))).to_be_focused()
                expect(page.get_by_text("The previous material is no longer available", exact=False)).to_be_visible()

    def test_comparability_legacy_and_ambiguous_rows_never_fabricate_an_action(self):
        """Keep scoped amounts and original cells legible without guessing an unavailable priority or a fiche pin."""
        page, _ = self.open(mode="no_pin")
        priority = page.get_by_role("region", name=PRIORITY)
        priority.get_by_role("button", name=FALLBACK + "10 · SYN-FLANGE", exact=True).press("Enter")
        expect(page.get_by_role("heading", name="Source details for 10 · SYN-FLANGE")).to_be_focused()
        expect(page.get_by_role("link", name="Open BOM row citation: Fixture · A4")).to_be_visible()
        table = page.get_by_role("table", name="Inputs (7)")
        expect(table.get_by_text("More than one published row matches this location.", exact=False)).to_be_visible()
        table.get_by_role("button", name=FALLBACK + "30 · SYN-PLATE", exact=True).click()
        expect(page.get_by_role("heading", name="Source details for 30 · SYN-PLATE")).to_be_focused()
        expect(table.get_by_role("link", name=ACTION + "30 · SYN-PLATE")).to_have_count(0)
        for mode, distinction in [("currency", "one documented currency"), ("zero", "zero material denominator"),
                                  ("legacy", "Evaluation date not reported"), ("zero_unknown", "Origin not established")]:
            with self.subTest(mode=mode):
                other, api = self.open(mode=mode)
                expect(other.get_by_role("table")).to_be_visible()
                expect(other.get_by_role("region", name=PRIORITY)).to_have_count(0)
                expect(other.get_by_text(distinction, exact=False).first).to_be_visible()
                if mode in {"currency", "zero"}:
                    expect(other.get_by_text("Not calculable", exact=True)).to_have_count(3)
                if mode == "legacy":
                    expect(other.get_by_text("689.8 CAD")).to_be_visible()
                    expect(other.get_by_role("button", name=FALLBACK + "10 · SYN-FLANGE", exact=True)).to_be_visible()
                self.assertEqual(api.writes, [])

    def test_reader_denial_and_scope_mismatch_never_expose_rows(self):
        """Hide all rows on a mismatched selection or private denial; anonymous cannot invoke the tracker."""
        for mode in ("mismatch", "forbidden"):
            with self.subTest(mode=mode):
                page, api = self.open(mode=mode)
                expect(page.get_by_role("alert")).to_be_visible()
                expect(page.get_by_role("table")).to_have_count(0)
                expect(page.get_by_text("SYN-FLANGE")).to_have_count(0)
                expect(page.get_by_text(QUOTE)).to_have_count(0)
                self.assertEqual(api.observations, [])
        page, api = self.open(role="anonymous", target=address("R2", with_optional=False))
        expect(page.get_by_role("button", name=re.compile("Sign in", re.I))).to_be_visible()
        expect(page.get_by_role("table")).to_have_count(0)
        self.assertEqual(api.reads, [])


if __name__ == "__main__":
    unittest.main()
