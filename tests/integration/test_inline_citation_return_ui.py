"""Exercise inline comparison continuity in Chrome using the compiled bundle."""
import os
import unittest
from pathlib import Path
from urllib.parse import parse_qs, urlsplit

from playwright.sync_api import expect, sync_playwright

from proof_case_browser_stub import BASE, DIST, FIRST, KEYS, MATERIAL, SECOND, fiche, reference
from selected_origin_conflict_stub import BLOCKER, ORIGIN_CELL, PRINTED, SHEET, SelectedOriginConflictStub, placed

DISCLOSURE = "Compare cited values"
BACK = "Back to business reading"
FOREIGN = "http://127.0.0.1:19166/unrelated"
CURSOR = "Q" * 32


def origin_check(here, other):
    """Produce a reciprocal check with original evidence independently pinned to each receipt."""
    return dict(field="declaredOrigin", equal=False,
                source=[placed(SHEET[here], ORIGIN_CELL[here], PRINTED[here])],
                target=[placed(SHEET[other], ORIGIN_CELL[other], PRINTED[other])])


class InlineCompareStub(SelectedOriginConflictStub):
    """Add inline citations; optionally put an identical own link in a neighboring disclosure."""
    def __init__(self, *, alternate=False, recorded=False):
        """Choose whether to add a moving neighbor or a previously recorded comparison."""
        super().__init__("reader")
        self.alternate = alternate
        self.recorded = recorded

    def applicability(self, document):
        """Locate both sides or reorder the original and spare entries after a technical read."""
        view = super().applicability(document)
        other = FIRST if document == MATERIAL else MATERIAL
        check = origin_check(document, other)
        same = dict(field="partId", equal=True, source=[placed(SHEET[document], "D4", "SYN-SPACER")],
                    target=[placed(SHEET[other], "D5", "SYN-SPACER")])
        view["suggestions"][0]["checks"] = [same, check]
        if self.alternate and document == MATERIAL:
            rival = dict(target=reference(SECOND) | {"label": "Spare declaration"},
                         state="restricted", reasons=[BLOCKER], checks=[check])
            index = 0 if self.technical_reads else 1
            view["suggestions"].insert(index, rival)
        if self.recorded:
            use, = super(SelectedOriginConflictStub, self).applicability(document)["recordedUses"]
            view["recordedUses"] = [use | {"target": reference(other), "declaredOriginCheck": check}]
            view["suggestions"] = []
        return view


class InlineCitationReturn(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Launch installed Chrome and require production, not product mock mode."""
        if not (DIST / "index.html").is_file():
            raise RuntimeError("Build the production frontend before running this check.")
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def page(self, url, *, mobile=True, **scenario):
        """Make a fresh browser context and intercept its synthetic loopback API only."""
        context = self.browser.new_context(locale="en-US", color_scheme="light" if mobile else "dark",
                                           viewport={"width": 390, "height": 844} if mobile else {"width": 1280, "height": 800},
                                           is_mobile=mobile, has_touch=mobile, reduced_motion="reduce", service_workers="block")
        self.addCleanup(context.close)
        stub = InlineCompareStub(**scenario)
        context.route("**/*", stub.respond)
        context.route(FOREIGN, lambda route: route.fulfill(body="<h1>Unrelated history entry</h1>", content_type="text/html"))
        page = context.new_page()
        page.goto(url)
        return page, stub

    def capture(self, page, name):
        """Save the current synthetic viewport only when the caller asks for local evidence."""
        if not (folder := os.environ.get("INLINE_CITATION_VISUAL")):
            return
        target = Path(folder)
        target.mkdir(parents=True, exist_ok=True)
        page.screenshot(path=str(target / f"{name}.png"), animations="disabled")

    def open_disclosure(self, disclosure, cite, keyboard=True):
        """Activate a cited value using the same DOM control a user sees."""
        disclosure.locator("summary").press("Enter")
        expect(disclosure.get_by_role("heading", level=3).first).to_have_text("Declared origin · Values differ")
        link = disclosure.get_by_role("link", name=f"{SHEET[cite]} · {ORIGIN_CELL[cite]}", exact=True)
        href = link.get_attribute("href")
        if keyboard:
            link.press("Enter")
        else:
            link.tap()
        return link, href

    def expect_cell(self, page, cite):
        """Verify the physical workbook header receives focus and the selected original is printed beside it."""
        header = page.get_by_role("rowheader", name=ORIGIN_CELL[cite], exact=True)
        expect(header).to_be_focused()
        expect(header.locator("..").get_by_role("cell", name=PRINTED[cite], exact=True)).to_be_visible()

    def test_four_ordinary_returns_restore_the_exact_issuing_disclosure(self):
        """Both directions and both original citations restore the same mobile row, disclosure and launcher."""
        for issuer in (MATERIAL, FIRST):
            for cited in (MATERIAL, FIRST):
                with self.subTest(issuer=issuer, cited=cited):
                    page, stub = self.page(fiche(issuer, after=CURSOR))
                    start = page.url
                    disclosure = page.get_by_text(DISCLOSURE, exact=True).locator("..")
                    link, href = self.open_disclosure(disclosure, cited, keyboard=issuer == cited)
                    path, query = urlsplit(href).fragment.split("?")
                    self.assertEqual(path, f"/documents/{cited}/cell")
                    self.assertEqual(parse_qs(query), dict(sheet=[SHEET[cited]], range=[ORIGIN_CELL[cited]],
                        rowKey=[KEYS[cited]], projectionVersion=["1"], **({"after": [CURSOR]} if cited == issuer else {})))
                    expect(page).to_have_url(BASE + "/" + href)
                    self.expect_cell(page, cited)
                    back = page.get_by_role("link", name=BACK, exact=True)
                    if cited == issuer:
                        back.press("Enter")
                    else:
                        back.tap()
                    expect(page).to_have_url(start)
                    expect(disclosure).to_have_js_property("open", True)
                    expect(disclosure.get_by_role("heading", level=3)).to_have_count(2)
                    expect(disclosure.get_by_role("heading", level=3).last).to_contain_text("Values match")
                    expect(link).to_be_focused()
                    expect(link).to_be_in_viewport(ratio=1)
                    expect(link).to_have_css("outline-style", "solid")
                    expect(link).to_have_css("outline-width", "3px")
                    state = page.evaluate("JSON.stringify(history.state)")
                    for private_value in (*KEYS.values(), *PRINTED.values(), start, href):
                        self.assertNotIn(private_value, state)
                    self.assertEqual(stub.writes, [])
                    self.capture(page, f"{'material' if issuer == MATERIAL else 'declaration'}-{'own' if issuer == cited else 'other'}")

    def test_native_back_restores_the_intended_duplicate_after_reordering(self):
        """An identical own citation in a now earlier proposal cannot steal native Back restoration."""
        page, stub = self.page(fiche(MATERIAL), alternate=True, mobile=False)
        intended = page.get_by_role("listitem").filter(has=page.get_by_role("link", name="Invented declaration · Fixture · A4"))
        decoy = page.get_by_role("listitem").filter(has=page.get_by_role("link", name="Spare declaration · Fixture · A4"))
        disclosure = intended.get_by_text(DISCLOSURE, exact=True).locator("..")
        link, href = self.open_disclosure(disclosure, MATERIAL)
        self.expect_cell(page, MATERIAL)
        page.go_back()
        expect(page).to_have_url(fiche(MATERIAL))
        expect(decoy.get_by_text(DISCLOSURE, exact=True).locator("..")).to_have_js_property("open", False)
        expect(link).to_be_focused()
        expect(link).to_be_in_viewport(ratio=1)
        page.go_forward()
        expect(page).to_have_url(BASE + "/" + href)
        self.expect_cell(page, MATERIAL)
        page.get_by_role("link", name=BACK, exact=True).press("Enter")
        expect(link).to_be_focused()
        self.assertEqual(stub.writes, [])

    def test_direct_and_foreign_predecessors_keep_their_normal_navigation(self):
        """A carried or hostile return URL cannot turn a direct technical read into a contextual Back."""
        direct = f"{BASE}/#/documents/{FIRST}/cell?sheet=Declaration&range=E5&rowKey=Declaration%2F5%2F1&projectionVersion=1"
        page, stub = self.page(FOREIGN)
        page.goto(direct + "&returnUrl=" + FOREIGN)
        self.expect_cell(page, FIRST)
        page.get_by_role("link", name=BACK, exact=True).press("Enter")
        expect(page).to_have_url(fiche(FIRST))
        other, _ = self.page(FOREIGN)
        other.goto(direct)
        self.expect_cell(other, FIRST)
        other.go_back()
        expect(other).to_have_url(FOREIGN)
        self.assertEqual(stub.writes, [])

    def test_recorded_inline_link_and_two_case_popups_remain_separate(self):
        """A recorded comparison returns locally; new-tab originals leave the selected proof case untouched."""
        page, stub = self.page(fiche(FIRST), recorded=True)
        disclosure = page.get_by_text(DISCLOSURE, exact=True).locator("..")
        link, _ = self.open_disclosure(disclosure, MATERIAL)
        self.expect_cell(page, MATERIAL)
        page.get_by_role("link", name=BACK, exact=True).press("Enter")
        expect(link).to_be_focused()
        case = page.get_by_role("link", name="Compare this source for the input", exact=True)
        case.press("Enter")
        panel = page.get_by_role("region", name="The selected originals disagree on origin", exact=True)
        for receipt, label in ((MATERIAL, "Open the BOM origin at"), (FIRST, "Open the selected source origin at")):
            with page.context.expect_page() as popup:
                panel.get_by_role("link", name=label, exact=False).press("Enter")
            self.expect_cell(popup.value, receipt)
            self.assertFalse(popup.value.evaluate("Boolean(history.state?.ficheInlineReading)"))
            popup.value.close()
            expect(panel).to_be_visible()
        page.get_by_role("link", name="Return to the cited row", exact=True).press("Enter")
        expect(page).to_have_url(fiche(FIRST))
        expect(case).to_be_focused()
        self.assertEqual(stub.writes, [])


if __name__ == "__main__":
    unittest.main()
