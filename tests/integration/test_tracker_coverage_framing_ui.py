"""Check what the compiled tracker actually shows before a reader acts or scrolls."""
import json
import os
import unittest
from pathlib import Path
from unittest.mock import patch

from playwright.sync_api import expect, sync_playwright

import proof_case_browser_stub
from tracker_ui_browser_stub import TrackerUiStub, address


CASES = {
    "en": ("Product value tracker", "Material-value coverage", "Origin evidence, not a compliance decision."),
    "es": ("Seguimiento de valor del producto", "Cobertura del valor de materiales",
           "Evidencia de origen, no una decisión de cumplimiento."),
    "fr": ("Suivi de la valeur du produit", "Couverture de la valeur des matières",
           "Preuves d’origine, pas de décision de conformité."),
}
METRICS = """node => {
    const text = document.createRange();
    text.selectNodeContents(node);
    const glyphs = text.getBoundingClientRect();
    const main = document.getElementById("main").getBoundingClientRect();
    const top = Math.max(glyphs.top, main.top, 0), bottom = Math.min(glyphs.bottom, main.bottom, innerHeight);
    const left = Math.max(glyphs.left, main.left, 0), right = Math.min(glyphs.right, main.right, innerWidth);
    const point = document.elementFromPoint((left + right) / 2, (top + bottom) / 2);
    return {
      top: glyphs.top, bottom: glyphs.bottom,
      ratio: glyphs.width && glyphs.height ? Math.max(0, bottom - top) * Math.max(0, right - left) /
              (glyphs.width * glyphs.height) : 0,
      onTop: !!point && node.contains(point), font: getComputedStyle(node).fontSize
    };
}"""


def snapshot(page, lang):
    """Measure rendered text geometry, current overflow and scroll rather than DOM visibility alone."""
    title, heading, note = CASES[lang]
    coverage = page.get_by_role("region", name=heading, exact=True)
    scopes = {
        "title": page.get_by_role("heading", name=title, exact=True, level=1),
        "cue": page.get_by_text(note, exact=True),
        "cta": page.locator("#tracker-priority-action"),
        "coverage": coverage.get_by_role("heading", level=2, name=heading, exact=True),
        "denominator": coverage.locator(".tracker-denominator"),
        "legal": coverage.locator(".tracker-caveat"),
    }
    for i, name in enumerate(("documented", "regional", "unknown")):
        scopes[name] = coverage.locator(".tracker-metrics--headline > div").nth(i).locator("dd").first
    measured = {name: node.evaluate(METRICS) if node.count() else None for name, node in scopes.items()}
    measured["layout"] = page.evaluate("""() => ({
        viewportWidth: innerWidth, viewportHeight: innerHeight,
        documentWidth: document.documentElement.scrollWidth, mainWidth: document.querySelector("main").scrollWidth,
        mainClientWidth: document.querySelector("main").clientWidth, scroll: document.querySelector("main").scrollTop
    })""")
    return measured


class TrackerCoverageFraming(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Run in installed Chrome with only the compiled app and synthetic fixture endpoint responses."""
        if not (proof_case_browser_stub.DIST / "index.html").is_file():
            raise RuntimeError("Build the production frontend before running this check.")
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def open(self, width, height, theme, priority, lang="en", scale=1):
        """Start at the tracker with a fresh locale and matching result with or without a priority."""
        context = self.browser.new_context(viewport={"width": width, "height": height}, color_scheme=theme,
                                           locale=lang, reduced_motion="reduce", device_scale_factor=scale,
                                           service_workers="block")
        self.addCleanup(context.close)
        fixture = TrackerUiStub("reader")
        fixture.mode = "normal" if priority else "zero_unknown"
        context.route("**/*", fixture.respond)
        page = context.new_page()
        page.goto(address())
        expect(page.get_by_role("region", name=CASES[lang][1], exact=True)).to_be_visible()
        page.evaluate("document.fonts.ready")
        return page

    def keep(self, page, name, measured):
        """Optionally capture the measured first frame under the supplied ignored evidence directory."""
        if not (target := os.environ.get("TRACKER_FRAMING_ARTIFACTS")):
            return
        path = Path(target)
        path.mkdir(parents=True, exist_ok=True)
        (path / f"{name}.json").write_text(json.dumps(measured, indent=2) + "\n", encoding="utf-8")
        page.screenshot(path=str(path / f"{name}.png"), animations="disabled")

    def assert_frame(self, page, frame, lang, priority, standard=True):
        """Require complete, unobscured framing and protect the existing controls and numeric context."""
        layout = frame["layout"]
        self.assertEqual(layout["scroll"], 0)
        self.assertLessEqual(layout["documentWidth"], layout["viewportWidth"], layout)
        self.assertLessEqual(layout["mainWidth"], layout["mainClientWidth"], layout)
        for name in ["title", "cue"]:
            self.assertIsNotNone(frame[name], name)
            self.assertGreaterEqual(frame[name]["ratio"], .99, (name, frame[name]))
            self.assertTrue(frame[name]["onTop"], (name, frame[name]))
        self.assertGreaterEqual(float(frame["cue"]["font"].removesuffix("px")), 14)
        self.assertLess(frame["title"]["bottom"], frame["cue"]["top"])
        self.assertLess(frame["cue"]["bottom"], frame["coverage"]["top"])
        if priority:
            action = page.locator("#tracker-priority-action")
            expect(action).to_have_accessible_description(CASES[lang][2])
            self.assertLess(frame["cue"]["bottom"], frame["cta"]["top"])
            if standard:
                self.assertGreaterEqual(frame["cta"]["ratio"], .99, frame["cta"])
                self.assertTrue(frame["cta"]["onTop"], frame["cta"])
        else:
            self.assertIsNone(frame["cta"])
        if standard:
            self.assertGreaterEqual(frame["denominator"]["ratio"], .99, frame["denominator"])
            if lang == "en":
                for name in ["documented", "regional", "unknown"]:
                    self.assertGreaterEqual(frame[name]["ratio"], .99, (name, frame[name]))
                    self.assertTrue(frame[name]["onTop"], (name, frame[name]))

    def test_default_first_frames(self):
        """At verified viewports, retain CTA and numerical meaning before any user action."""
        baseline = os.environ.get("TRACKER_FRAMING_BASELINE_DIST")
        for width, height in [(1280, 800), (390, 844)]:
            for theme in ("dark", "light"):
                for priority in (True, False):
                    name = f"{width}x{height}-{theme}-{'priority' if priority else 'no-priority'}"
                    with self.subTest(frame=name):
                        page = self.open(width, height, theme, priority)
                        current = snapshot(page, "en")
                        self.keep(page, "current-" + name, current)
                        self.assert_frame(page, current, "en", priority)
                        if baseline:
                            with patch.object(proof_case_browser_stub, "DIST", Path(baseline).resolve()):
                                reference = self.open(width, height, theme, priority)
                                previous = snapshot(reference, "en")
                                self.keep(reference, "baseline-" + name, previous)
                            for key in ("denominator", "documented", "regional", "unknown"):
                                self.assertLessEqual(current[key]["top"], previous[key]["top"], key)
                                self.assertGreaterEqual(current[key]["ratio"], previous[key]["ratio"], key)

    def test_locale_and_zoom_reflow(self):
        """Keep the copy, layout and keyboard-readable explanation at mobile and doubled scale."""
        profiles = [(390, 844, 1, "es"), (390, 844, 1, "fr"), (320, 640, 1, "fr"), (640, 400, 2, "en")]
        for width, height, scale, lang in profiles:
            with self.subTest(width=width, height=height, scale=scale, lang=lang):
                page = self.open(width, height, "light", True, lang, scale)
                before = snapshot(page, lang)
                self.keep(page, f"reflow-{width}x{height}-{scale}x-{lang}", before)
                self.assert_frame(page, before, lang, priority=True, standard=height == 844)
                legal = page.locator(".tracker-caveat")
                expect(legal).to_contain_text("RVC")
                main = page.get_by_role("main")
                main.focus()
                for _ in range(20):
                    rect = legal.evaluate(METRICS)
                    if rect["ratio"] >= .99 and rect["onTop"]:
                        break
                    key = "ArrowUp" if rect["top"] < 56 else "PageDown" if rect["top"] > height * 1.5 else "ArrowDown"
                    main.evaluate("""node => {
                        window.trackerTestScrollEnded = false;
                        node.addEventListener("scrollend", () => { window.trackerTestScrollEnded = true; }, { once: true });
                    }""")
                    page.keyboard.press(key)
                    page.wait_for_function("window.trackerTestScrollEnded === true", timeout=2000)
                expect(legal).to_be_in_viewport(ratio=.95)
                self.assertGreaterEqual(legal.evaluate(METRICS)["ratio"], .95)


if __name__ == "__main__":
    unittest.main()
