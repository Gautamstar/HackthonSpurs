"""Test exceptional UI states in the real production bundle with exclusively synthetic, intercepted HTTP responses."""
import json
import mimetypes
import os
from pathlib import Path
import unittest
from urllib.parse import parse_qs, urlsplit

from playwright.sync_api import expect, sync_playwright
from fiche_unavailable_label_fixture import scan_rows

DIST = Path(__file__).resolve().parents[2] / "frontend" / "dist"
DOC = "53f246d2-09db-487c-b961-09c1dfe3fd47"
BASE = "http://127.0.0.1:19161"
LOC = {"kind": "csvCell", "row": 2, "column": 1}
ROW = {"kind": "material", "label": "Invented spacer", "rowKey": "csv/2", "scopeKey": None, "locator": LOC,
       "issues": ["missing_fields"], "fields": [{"field": "quantity", "literal": None, "normalized": None, "unit": None,
       "status": "missing", "evidence": [{"excerpt": "", "locator": LOC, "cellSource": None}]}]}


class FicheStates(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Use Chromium with the already-built app; refuse a missing distribution instead of passing vacuously."""
        assert (DIST / "index.html").is_file(), "Run the frontend production build first."
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def open_fixture(self, path, pending=False, lookup="insufficient_identity", paginated=False, row_level=False, scan=False):
        """Serve static assets and synthetic endpoint responses entirely in the test browser context."""
        context = self.browser.new_context(locale="en-US", viewport={"width": 390, "height": 844}, color_scheme="dark",
                                           service_workers="block")
        self.addCleanup(context.close)
        page = context.new_page()
        calls = []
        reads = 0

        def respond(route):
            """Validate local origin and only answer the small GET surface this source view legitimately uses."""
            nonlocal reads
            url = urlsplit(route.request.url)
            if url.netloc != urlsplit(BASE).netloc:
                return route.abort()
            if not url.path.startswith("/api/"):
                file = (DIST / (url.path.lstrip("/") or "index.html")).resolve()
                if not file.is_relative_to(DIST.resolve()) or not file.is_file():
                    return route.fulfill(status=404)
                return route.fulfill(body=file.read_bytes(), content_type=mimetypes.guess_type(file)[0] or "text/plain")
            calls.append((route.request.method, url.path))
            status = 200
            if url.path == "/api/auth/me":
                body = dict(id=DOC, username="invented", displayName="Synthetic reader", active=True, role="reader")
            elif url.path.endswith("/observations"):
                reads += 1
                waiting = pending and reads == 1
                body = dict(documentId=DOC, readingState="Completed", status="awaiting_projection" if waiting else "partial",
                            failureCode=None, mediaType="text/csv", sendToOcr=False, originalDownloadAllowed=False,
                            createdAt="2026-11-01T12:00:00Z", projectionVersion=1, sourceFingerprint=None,
                            readerVersion="synthetic", issues=[] if waiting else ["missing_fields"],
                            rowCount=0 if waiting else 1, observedRows=0 if waiting else 1, fieldCount=0 if waiting else 1,
                            items=[] if waiting else [ROW], nextCursor=None)
                if row_level and not waiting:
                    body["items"] = [ROW | {"locator": {"kind": "csvCell", "row": 2}}]
                if scan:
                    items = scan_rows(parse_qs(url.query).get("rowKey", [None])[0])
                    body.update(mediaType="application/pdf", readerVersion="local-pdf/1:tesseract", rowCount=2,
                                observedRows=2, fieldCount=2, issues=["unattributed_text"], items=items)
                if paginated and "rowKey=" not in url.query:
                    cursor = parse_qs(url.query).get("cursor", [""])[0]
                    number = {"": 1, "Y" * 32: 2, "Z" * 32: 3}[cursor]
                    body["items"] = [ROW | {"label": f"Invented page {number}"}]
                    body["nextCursor"] = {1: "Y" * 32, 2: "Z" * 32, 3: None}[number]
                if "projectionVersion=99" in url.query:
                    status, body = 409, {"code": "observation_version_changed"}
            elif url.path.endswith("/applicability"):
                key = parse_qs(url.query).get("rowKey", [ROW["rowKey"]])[0]
                body = dict(source=dict(documentId=DOC, rowKey=key, projectionVersion=1, trackerScope=None),
                            asOf="2026-11-29", recordedUses=[], suggestions=[],
                            lookupState="unsupported_kind" if scan else lookup, truncated=lookup=="limited")
            elif url.path == "/api/workspace/evidence/documents":
                body = dict(items=[dict(documentId=DOC, label="Invented packing slip", kind="document")], nextCursor=None)
            elif url.path == "/api/documents/" + DOC:
                body = dict(id=DOC, state="Completed", attempt=1)
            elif url.path.endswith("/result"):
                body = dict(documentId=DOC, version="1", readerVersion="csv/1", fragments=[], warnings=[],
                            csv={"rowCount": 2, "blankCells": [LOC]})
            else:
                status, body = 404, {"code": "unknown_error"}
            route.fulfill(status=status, body=json.dumps(body), content_type="application/json",
                          headers={"Cache-Control": "no-store"})

        page.route("**/*", respond)
        page.goto(BASE + "/#/documents/" + DOC + path)
        return page, calls

    def test_pending_partial_and_explicit_blank(self):
        """Pending must not claim zero results; terminal partial keeps a named row and its actual blank CSV citation."""
        page, calls = self.open_fixture("/fiche", pending=True)
        fiche = page.locator("article.fiche")
        expect(fiche.get_by_text("This view updates automatically.", exact=False)).to_be_visible()
        expect(fiche.get_by_text("No structured rows were published.")).to_have_count(0)
        fiche.get_by_role("link", name="Invented spacer", exact=True).click(timeout=10000)
        first_field = fiche.get_by_role("rowheader", name="Quantity")
        expect(first_field).to_be_visible()
        table = fiche.get_by_role("table")
        self.assertLess(first_field.bounding_box()["y"] - table.bounding_box()["y"], 80)
        expect(fiche.get_by_role("cell", name="Not supplied", exact=False)).to_be_visible()
        expect(fiche.get_by_text("Not enough identifiers to search for matches.")).to_be_visible()
        expect(fiche.get_by_text("No unlinked matches found", exact=False)).to_have_count(0)
        expect(fiche.get_by_role("link", name="Download original")).to_have_count(0)
        fiche.locator("table a[href*='/csv/2?']").click()
        expect(page.locator(".fiche-source-target")).to_be_focused()
        expect(page.locator(".fiche-source-target")).to_contain_text("Explicit blank cell")
        self.assertFalse(any(method != "GET" for method, _ in calls))

    def test_two_explicit_returns_preserve_issuing_cell_and_later_page(self):
        """Use both in-app returns, not browser Back, after opening a row on a known later source page."""
        cursor = "Y" * 32
        page, _ = self.open_fixture("/fiche?after=" + cursor)
        row = page.locator(".fiche-rows").get_by_role("link", name="Invented spacer")
        expect(page.get_by_role("link", name="First rows")).to_be_visible()
        expect(page.get_by_role("link", name="Previous rows")).to_have_count(0)
        row.click()
        source = page.locator("article.fiche table a[href*='/csv/2?']").first
        source.click()
        expect(page.locator(".fiche-source-target")).to_be_focused()
        page.get_by_role("link", name="Back to business reading").click()
        expect(source).to_be_focused()
        page.get_by_role("link", name="Back to document details").click()
        expect(page).to_have_url(BASE + "/#/documents/" + DOC + "/fiche?after=" + cursor)
        expect(row).to_be_focused()

    def test_previous_after_return_uses_the_actual_visited_predecessor(self):
        """From a third-page citation return to page three, then walk backward through physical pages two and one."""
        page, _ = self.open_fixture("/fiche", paginated=True)
        for _ in range(2):
            page.get_by_role("link", name="Next rows").click()
        page.get_by_role("link", name="Invented page 3").click()
        page.locator("article.fiche table a[href*='/csv/2?']").first.click()
        page.get_by_role("link", name="Back to business reading").click()
        page.get_by_role("link", name="Back to document details").click()
        expect(page.get_by_role("link", name="Invented page 3")).to_be_focused()
        page.get_by_role("link", name="Previous rows").click()
        expect(page.get_by_role("link", name="Invented page 2")).to_be_visible(timeout=2500)
        page.get_by_role("link", name="Previous rows").click()
        expect(page.get_by_role("link", name="Invented page 1")).to_be_visible()

    def test_csv_row_names_cited_fields_without_inventing_a_column(self):
        """Identify the printed row independently of the field's real cell link in both summary and detail."""
        page, _ = self.open_fixture("/fiche", row_level=True)
        rows = page.locator(".fiche-rows")
        expect(rows).to_contain_text("CSV row 2 · See exact locations in the individual fields.")
        expect(rows.locator("a[href*='/csv/2?']")).to_have_count(0)
        rows.get_by_role("link", name="Invented spacer").click()
        expect(page.locator("article.fiche")).to_contain_text("CSV row 2 · See exact locations in the individual fields.")
        expect(page.locator("article.fiche table a[href*='/csv/2?']")).to_have_count(1)

    def test_scan_names_unavailable_value_only_on_its_cited_label(self):
        """Keep visible text and unverified field value distinct in both the list and its selected physical row."""
        page, calls = self.open_fixture("/fiche", scan=True)
        reason = "Text read on this row: “Article”. No associated value could be verified here."
        rows = page.locator(".fiche-rows")
        genuine = rows.get_by_role("link", name="Article", exact=True)
        ordinary = rows.get_by_role("link", name="PAGE ROGNEE", exact=True).locator("..")
        expect(ordinary.get_by_text(reason, exact=True)).to_have_count(0)
        expect(genuine.locator("..").get_by_text(reason, exact=True)).to_be_visible()
        cite = "Page 3 · fragment 3 · visual row 2"
        expect(genuine.locator("..").get_by_role("link", name=cite, exact=True)).to_be_visible()
        genuine.press("Enter")
        selected = page.locator("article.fiche")
        expect(selected.get_by_role("heading", name="Article", exact=True)).to_be_focused()
        expect(selected.get_by_text(reason, exact=True)).to_be_visible()
        expect(selected.get_by_role("link", name=cite, exact=True).first).to_be_visible()
        raw_row = selected.get_by_role("rowheader", name="Source text", exact=True).locator("..")
        expect(raw_row.locator("td").first).to_have_text("Article")
        expect(selected.get_by_role("rowheader", name="Part identifier", exact=True)).to_have_count(0)
        expect(selected.get_by_text("This request does not identify an exact material", exact=False)).to_have_count(0)
        expect(selected.get_by_text("Part of a row may be cut off or unclassified.", exact=True)).to_have_count(0)
        self.assertFalse(any(method != "GET" for method, _ in calls))

    def test_stale_pinned_row_cannot_show_sibling(self):
        """A stale generation must show a recoverable refusal rather than quietly reopening the first available row."""
        page, _ = self.open_fixture("/fiche?rowKey=csv%2F2&projectionVersion=99")
        expect(page.get_by_text("The requested view could not be opened.")).to_be_visible()
        expect(page.get_by_role("table")).to_have_count(0)
        page.get_by_role("link", name="Open the current document").click()
        expect(page.get_by_role("link", name="Invented spacer", exact=True)).to_be_visible()
        expect(page.get_by_role("link", name="Download original")).to_have_count(0)

    def test_partial_relation_window_never_claims_exhaustion(self):
        """A truncated window must disclose that it cannot support a complete negative finding."""
        page, _ = self.open_fixture("/fiche?rowKey=csv%2F2&projectionVersion=1", lookup="limited")
        expect(page.get_by_text("Only part of the result is shown.", exact=False)).to_be_visible()
        expect(page.get_by_text("No unlinked matches found", exact=False)).to_have_count(0)


if __name__ == "__main__":
    unittest.main(verbosity=2)
