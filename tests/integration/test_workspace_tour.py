"""PR37 compatibility: a first private route is not replaced by unsolicited help."""
import os
from pathlib import Path
import unittest

from playwright.sync_api import expect, sync_playwright

from product_proof_browser import summaries
from product_proof_fixture import login, upload, workspace


def sign_in(page, target, *, reader=False):
    """Use the published local-only fixture account to sign in from the supplied address."""
    page.goto(target)
    form = page.get_by_role("form", name="Sign in")
    expect(form).to_be_visible()
    form.get_by_label("Username").fill("demo.lector" if reader else "demo.admin")
    form.get_by_label("Password").fill("LocalDemo-Reader-2026" if reader else "LocalDemo-Admin-2026")
    form.get_by_role("button", name="Sign in", exact=True).click()


def open_help(page, *, keyboard=True):
    """Use the toolbar with the selected input and wait for its focused dialog."""
    launcher = page.get_by_role("button", name="Start the guided tour")
    if keyboard:
        launcher.focus()
        launcher.press("Enter")
    else:
        launcher.tap()
    tour = page.get_by_role("dialog", name="Workspace at a glance")
    expect(tour).to_be_focused()
    return launcher, tour


class WorkspaceTour(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Provision the real loopback UI/API/database/worker and seed one invented receipt."""
        cls.base, _ = workspace(cls.addClassCleanup)
        cookie = login(cls.base)
        receipt = upload(cls.base, cookie, "invented-tour-source.xlsx", "7318.15")
        summaries(cls.base, cookie, receipt)
        cls.citation = f"{cls.base}/#/documents/{receipt}/cell?sheet=Demo&range=F2"
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def context(self, **settings):
        """Return a new empty browser profile with the given viewport and input settings."""
        context = self.browser.new_context(locale="en-US", **settings)
        self.addCleanup(context.close)
        return context

    def capture(self, page, stage):
        """Write a synthetic screenshot only when the caller explicitly enables local capture."""
        if os.environ.get("SPURS_TOUR_CAPTURE") == "1":
            target = Path(".local/workspace-tour")
            target.mkdir(parents=True, exist_ok=True)
            page.screenshot(path=target / f"{stage}.png")

    def test_first_login_opens_exact_citation_in_clean_mobile_browser(self):
        """Log in without stored tour state and retain the exact receipt, sheet, cell and value."""
        page = self.context(viewport={"width": 390, "height": 844}, is_mobile=True, has_touch=True).new_page()
        sign_in(page, self.citation, reader=True)
        expect(page).to_have_url(self.citation)
        cell = page.get_by_role("rowheader", name="F2", exact=True)
        expect(cell).to_be_focused()
        expect(page.get_by_role("row").filter(has=cell)).to_contain_text("7318.15")
        expect(page.get_by_role("dialog")).to_have_count(0)
        self.capture(page, "mobile-citation")
        length = page.evaluate("history.length")
        _, tour = open_help(page, keyboard=False)
        tour.get_by_role("button", name="Skip tour").click()
        expect(tour).to_have_count(0)
        expect(page).to_have_url(self.citation)
        expect(cell).to_be_focused()
        self.assertEqual(page.evaluate("history.length"), length)

    def test_root_has_no_tour_until_keyboard_start_and_escape_returns_focus(self):
        """Keep the first landing usable without help and preserve keyboard help when requested."""
        page = self.context(viewport={"width": 1280, "height": 800}).new_page()
        sign_in(page, self.base + "/")
        expect(page.get_by_role("heading", name="Documents", exact=True)).to_be_visible()
        expect(page.get_by_role("dialog")).to_have_count(0)
        expect(page).to_have_url(self.base + "/")
        length = page.evaluate("history.length")
        launcher, tour = open_help(page)
        self.capture(page, "desktop-manual-help")
        tour.press("ArrowRight")
        next_step = page.get_by_role("dialog", name="More workspace tools")
        expect(next_step).to_be_focused()
        next_step.press("Escape")
        expect(page.get_by_role("dialog")).to_have_count(0)
        expect(launcher).to_be_focused()
        expect(page).to_have_url(self.base + "/")
        self.assertEqual(page.evaluate("history.length"), length)


if __name__ == "__main__":
    unittest.main()
