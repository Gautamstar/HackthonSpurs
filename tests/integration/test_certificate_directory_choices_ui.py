"""Compiled UI counterexamples for printed, contradictory and absent origins on otherwise identical rows."""
import os
from pathlib import Path
import unittest
from urllib.parse import urlsplit

from playwright.sync_api import expect, sync_playwright

from proof_case_browser_stub import BASE, CREATED, DIST, FIRST, CaseBrowserStub

PART = "SYN-ORIGIN-CHOICE"
LABELS = {"en": ("Declared origin", "Not identified in this summary", "Conflicting values"),
          "es": ("Origen declarado", "Sin identificar en este resumen", "Valores en conflicto"),
          "fr": ("Origine déclarée", "Non identifiée dans ce résumé", "Valeurs contradictoires")}


def entry(row, origins, status):
    """Place the supplied literals on one synthetic certificate, using a different normalized value as a canary."""
    locator = dict(kind="cells", sheet="Printed", range=f"A{row}")
    fields = [dict(field="declaredOrigin", literal=literal, normalized="NORMALIZED-MARKER", unit=None,
                   status=status, evidence=[dict(locator=locator | {"range": f"E{row}"}, excerpt=literal, cellSource="literal")])
              for literal in origins]
    return dict(id=f"{row:064x}", documentId=FIRST, projectionVersion=1, rowKey=f"Printed/{row}", scopeKey="same",
                kind="supplier_declaration", label=PART, locator=locator, readingState="Completed", status="available",
                mediaType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", createdAt=CREATED,
                scopeCount=None, issues=[], fields=fields)


class CertificateDirectoryChoices(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Launch the installed browser for the real frontend bundle, without a live API."""
        if not (DIST / "index.html").is_file():
            raise RuntimeError("Build the production frontend before running this check.")
        runner = sync_playwright().start()
        cls.addClassCleanup(runner.stop)
        cls.browser = runner.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def verify_locale(self, language, width, theme):
        """Check accessible names, first-column placement and navigation for the given language, width and theme."""
        context = self.browser.new_context(locale=language, viewport={"width": width, "height": 844},
                                           color_scheme=theme, service_workers="block")
        self.addCleanup(context.close)
        page = context.new_page()
        stub = CaseBrowserStub("reader")
        rows = [entry(2, ["China"], "candidate"), entry(3, ["Canada"], "candidate"), entry(4, [], "missing"),
                entry(5, ["China", "Canada"], "conflict")]
        writes = []
        context.route("**/*", stub.respond)
        context.route("**/api/workspace/evidence/certificates?*", lambda route: route.fulfill(json={"items": rows, "nextCursor": None}))
        page.on("request", lambda req: writes.append(req.method) if urlsplit(req.url).path.startswith("/api/") and req.method != "GET" else None)
        page.goto(BASE + "/#/certificates")
        origin, unknown, conflict = LABELS[language]
        cells = page.get_by_role("rowheader")
        expect(cells).to_have_count(4)
        for index, output in enumerate(("China", "Canada", unknown, "China · Canada · " + conflict)):
            link = cells.get_by_role("link", name=f"{PART} {origin}: {output}", exact=True)
            expect(link).to_be_visible()
            self.assertIn(f"rowKey=Printed%2F{index + 2}", link.get_attribute("href"))
            bounds = link.locator("span.directory__meta").bounding_box()
            self.assertIsNotNone(bounds)
            self.assertLessEqual(bounds["x"] + bounds["width"], width)
            self.assertGreaterEqual(bounds["x"], 0)
        expect(page.get_by_text("NORMALIZED-MARKER", exact=False)).to_have_count(0)
        if folder := os.environ.get("SPURS_CERTIFICATE_VISUAL"):
            directory = Path(folder)
            directory.mkdir(exist_ok=True, parents=True)
            cells.first.scroll_into_view_if_needed()
            page.screenshot(path=str(directory / f"certificates-{language}-{width}-{theme}.png"))
        self.assertEqual(writes, [])

    def test_declaration_links_distinguish_printed_countries_without_worksheet_hints(self):
        """Single, missing and conflicting row-local literals remain distinguishable across three languages and both themes."""
        for language, width, theme in (("en", 390, "dark"), ("es", 390, "light"), ("fr", 1280, "dark")):
            with self.subTest(language=language, width=width, theme=theme):
                self.verify_locale(language, width, theme)


if __name__ == "__main__":
    unittest.main()
