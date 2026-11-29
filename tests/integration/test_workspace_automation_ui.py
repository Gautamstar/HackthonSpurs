"""Exercise Workspace automation in compiled Chrome with local synthetic HTTP responses only."""
import os
from pathlib import Path
import unittest

from playwright.sync_api import expect, sync_playwright

from proof_case_browser_stub import BASE, DIST, MATERIAL, fiche
from workspace_automation_fixture import CATALOG, INVENTORY, SAMPLE, SUMMARY, ZERO, AutomationFixture

TOKENS = {
    "en": ("Document processing", "Total documents", "This does not count human reviews.", "Open documents",
           ("Reading available", "Partial reading", "Processing pending", "Reading unavailable", "Unclassified")),
    "es": ("Procesamiento de documentos", "Total de documentos", "No cuenta las revisiones humanas.", "Abrir documentos",
           ("Lectura disponible", "Lectura parcial", "Procesamiento pendiente", "Lectura no disponible", "Sin clasificar")),
    "fr": ("Traitement des documents", "Nombre total de documents", "Les révisions humaines ne sont pas comptées.",
           "Ouvrir les documents", ("Lecture disponible", "Lecture partielle", "Traitement en attente",
                                   "Lecture indisponible", "Non classés")),
}


class WorkspaceAutomationUi(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Launch installed Chromium after verifying the production frontend was built."""
        assert (DIST / "index.html").is_file(), "Build frontend before running this test."
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def page_for(self, stub, *, lang="en", width=1280, theme="light"):
        """Open Workspace in a fresh isolated profile with no fixture writes or external traffic."""
        locale = {"en": "en-US", "es": "es-MX", "fr": "fr-CA"}[lang]
        context = self.browser.new_context(locale=locale, viewport=dict(width=width, height=844 if width < 600 else 800),
                                           color_scheme=theme, service_workers="block", has_touch=width < 600)
        self.addCleanup(context.close)
        context.route("**/*", stub.respond)
        page = context.new_page()
        if stub.held:
            with page.expect_request(lambda request: request.url.endswith(SUMMARY)):
                page.goto(BASE + "/#/workspace")
        else:
            page.goto(BASE + "/#/workspace")
        return page

    def capture(self, page, filename):
        """Write evidence only when the caller selects a local ephemeral capture directory."""
        destination = os.environ.get("SPURS_AUTOMATION_CAPTURE")
        if destination:
            target = Path(destination)
            target.mkdir(parents=True, exist_ok=True)
            page.screenshot(path=target / f"{filename}.png")

    def assert_passive(self, stub, summary_reads=1):
        """Allow one bounded page per catalog but reject cursor fan-out, paged counts and mutations."""
        allowed_reads = CATALOG | {SUMMARY, "/api/auth/me", "/api/workspace/continuation"}
        self.assertCountEqual([(path, q) for _, path, q in stub.requests if path in CATALOG],
                              [(path, "sort=newest&limit=6") for path in CATALOG] if summary_reads else [])
        self.assertTrue(all(method == "GET" and path in allowed_reads for method, path, _ in stub.requests), stub.requests)
        self.assertEqual([(method, query) for method, path, query in stub.requests if path == SUMMARY],
                         [("GET", "")] * summary_reads)

    def test_localized_dashboard_for_both_roles_at_desktop_and_mobile(self):
        """Display all partition counts and honest scope, no inferred links or eager work."""
        configurations = [("en", 390, "light", "admin"), ("en", 1280, "dark", "reader"),
                          ("es", 1280, "light", "admin"), ("es", 390, "dark", "reader"),
                          ("fr", 390, "dark", "admin"), ("fr", 1280, "light", "reader"),
                          ("fr", 320, "light", "reader")]
        for lang, width, theme, role in configurations:
            with self.subTest(lang=lang, width=width, theme=theme, role=role):
                stub = AutomationFixture(role)
                page = self.page_for(stub, lang=lang, width=width, theme=theme)
                title, total, boundary, documents, labels = TOKENS[lang]
                region = page.get_by_role("region", name=title, exact=True)
                expect(region.get_by_text(boundary, exact=True)).to_be_visible()
                expect(region.get_by_role("term")).to_have_text([total, *labels])
                expect(region.get_by_role("definition")).to_have_text([str(value) for value in SAMPLE.values()])
                expect(region.get_by_role("link")).to_have_count(1)
                expect(region.get_by_role("link", name=documents)).to_have_attribute("href", "#/documents")
                costs = page.locator("section.workspace-costs")
                expect(costs.get_by_text("12.5000", exact=True)).to_be_visible()
                expect(costs.get_by_text("83.75", exact=True)).to_be_visible()
                expect(costs.get_by_text("CAD", exact=True)).to_be_visible()
                expect(costs.get_by_text("USD", exact=True)).to_be_visible()
                expect(costs.get_by_text("17.10", exact=True)).to_be_visible()
                expect(costs.get_by_role("link", name="Fixture · D4")).to_have_attribute(
                    "href", f"#/documents/{MATERIAL}/cell?sheet=Fixture&range=D4&rowKey=BOM%2F4%2F1&projectionVersion=1")
                expect(costs.get_by_text("96.25", exact=True)).to_have_count(0)
                expect(costs.get_by_role("listitem").filter(has_text="COST-C").get_by_role("definition")).to_have_count(0)
                expect(page.locator(".workspace-overview__areas a[href='#/products']")).to_be_visible()
                expect(page.locator(".workspace-overview__areas a[href='#/review']")).to_be_visible()
                expect(page.locator(".workspace-overview a.btn--primary")).to_have_count(int(role == "admin"))
                expect(page.locator("main .workspace-overview__legacy > summary")).to_have_count(int(role == "admin"))
                self.assertTrue(page.evaluate("(w) => document.documentElement.scrollWidth <= w && "
                                              "document.querySelector('main').scrollWidth <= "
                                              "document.querySelector('main').clientWidth", width))
                self.assert_passive(stub)
                self.capture(page, f"{lang}-{width}-{theme}-{role}")
                self.capture(costs, f"costs-{lang}-{width}-{theme}-{role}")

    def test_loading_failure_malformed_and_true_zero_are_distinct(self):
        """Keep the refresh button focused and never substitute a zero for unavailable data."""
        stub = AutomationFixture("reader", held=True)
        page = self.page_for(stub, width=390)
        region = page.get_by_role("region", name=TOKENS["en"][0])
        refresh = region.get_by_role("button", name="Refresh counts")
        expect(region.get_by_role("status")).to_have_text("Loading processing counts…")
        expect(refresh).to_be_disabled()
        expect(region.get_by_role("definition")).to_have_count(0)
        stub.summary_status = 503
        self.assertIsNotNone(stub.release)
        stub.held = False
        stub.release()
        expect(region.get_by_role("alert")).to_contain_text("could not be loaded")
        expect(region.get_by_role("definition")).to_have_count(0)
        self.capture(page, "en-390-unavailable")
        stub.summary_status = 200
        for i, payload in enumerate((SAMPLE | {"unclassifiedDocuments": 7}, SAMPLE | {"totalDocuments": -1},
                                     SAMPLE | {"totalDocuments": 9_007_199_254_740_992}, {}), start=2):
            stub.payload = payload
            with page.expect_response(lambda res: res.url.endswith(SUMMARY)):
                refresh.press("Enter")
            expect(region.get_by_role("alert")).to_contain_text("could not be loaded")
            expect(region.get_by_role("definition")).to_have_count(0)
            expect(refresh).to_be_focused()
            self.assert_passive(stub, i)
        stub.payload = ZERO
        refresh.press("Enter")
        expect(region.get_by_role("definition")).to_have_text(["0"] * 6)
        expect(region.get_by_text("No documents have been added to this workspace yet.")).to_be_visible()
        expect(region.get_by_role("alert")).to_have_count(0)
        expect(refresh).to_be_focused()
        self.assert_passive(stub, 6)
        self.capture(page, "en-390-zero")

    def test_legacy_requires_keyboard_activation_and_stops_at_one_page(self):
        """Keep admin-first-page analysis separate and do not paginate or change any records."""
        stub = AutomationFixture("admin")
        page = self.page_for(stub)
        expect(page.get_by_role("region", name=TOKENS["en"][0]).get_by_role("definition")).to_have_count(6)
        disclosure = page.get_by_text("First-page analysis", exact=True)
        expect(disclosure).to_be_visible()
        self.assert_passive(stub)
        disclosure.press("Enter")
        expect(disclosure).to_be_focused()
        legacy = page.get_by_role("region", name="First-page analysis")
        expect(legacy.get_by_text("1 of 1", exact=True)).to_be_visible()
        expect(page.get_by_text("These are not workspace totals or human reviews.", exact=False)).to_be_visible()
        expect(legacy.get_by_role("link", name="Possible recovery leads 0")).to_have_attribute("href", "#/money")
        self.assertEqual([q for method, path, q in stub.requests if path == INVENTORY], [""])
        self.assertEqual(sum(path.endswith("/result") for _, path, _ in stub.requests), 1)
        self.assertEqual(sum(path == SUMMARY for _, path, _ in stub.requests), 1)
        self.assertTrue(all(method == "GET" for method, _, _ in stub.requests))
        disclosure.press("Enter")
        expect(legacy).to_have_count(0)

    def test_workspace_without_session_does_not_request_summary(self):
        """Do not fetch or expose private processing data before verifying the account."""
        stub = AutomationFixture("reader")
        stub.authenticated = False
        page = self.page_for(stub)
        expect(page.get_by_role("form", name="Sign in")).to_be_visible()
        expect(page.get_by_role("region", name=TOKENS["en"][0])).to_have_count(0)
        self.assert_passive(stub, 0)

    def test_continuation_keeps_exact_target_and_is_opt_in(self):
        """Keep Workspace selected until the operator activates the previously saved row."""
        stub = AutomationFixture("admin", resume=True)
        page = self.page_for(stub)
        expect(page.get_by_role("region", name=TOKENS["en"][0]).get_by_role("definition")).to_have_count(6)
        button = page.get_by_role("region", name="Continue work").get_by_role("button", name="Continue", exact=True)
        expect(button).to_be_visible()
        expect(page).to_have_url(BASE + "/#/workspace")
        self.assert_passive(stub)
        button.press("Enter")
        expect(page).to_have_url(fiche(MATERIAL))
        self.assertEqual(sum(path == SUMMARY for _, path, _ in stub.requests), 1)
        self.assertTrue(all(method == "GET" for method, _, _ in stub.requests))

    def test_tour_is_optional_and_says_no_human_review_counts(self):
        """Use the existing tour name and focus handoff without triggering legacy analysis."""
        stub = AutomationFixture("reader")
        page = self.page_for(stub, width=390)
        expect(page.get_by_role("dialog")).to_have_count(0)
        launcher = page.get_by_role("button", name="Start the guided tour")
        launcher.press("Enter")
        tour = page.get_by_role("dialog", name="Workspace at a glance")
        expect(tour).to_be_focused()
        expect(tour).to_contain_text("across all documents in the workspace")
        expect(tour).to_contain_text("These counts do not include human reviews.")
        tour.press("Escape")
        expect(tour).to_have_count(0)
        expect(launcher).to_be_focused()
        expect(page).to_have_url(BASE + "/#/workspace")
        self.assert_passive(stub)


if __name__ == "__main__":
    unittest.main()
