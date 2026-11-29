"""Walk Task E from private business discovery through an actual source and back against a synthetic full stack."""
from datetime import datetime, timezone
import os
import re
import unittest
from urllib.parse import parse_qs, urlsplit
from uuid import uuid4

from playwright.sync_api import expect, sync_playwright

from origin_vault_coverage_probe import DECLARATION, IDENTITY, decisions, review_row
from origin_vault_directory_cases import BOM, CERTIFICATE_SHEET, DECLARATION_BOOK, R1, R2
from origin_vault_fixtures import XLSX, certificates, clean_bom
from product_proof_fixture import login, workspace
from test_workspace_business_directory import publish
from test_workspace_tour import sign_in
from workspace_client import api_json


class TrackerGapBrowser(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start one synthetic web/API/database/workers stack and admit the two independent S0 inputs."""
        cls.base, _ = workspace(cls.addClassCleanup)
        cls.admin, cls.reader = login(cls.base), login(cls.base, reader=True)
        cls.bom = publish(cls.base, cls.admin, BOM, XLSX, clean_bom())
        cls.declaration = publish(cls.base, cls.admin, DECLARATION_BOOK, XLSX, certificates())
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def request(self, cookie, path, data=None):
        """Set up only deliberate isolated authority actions, never substitute an HTTP read for browser discovery."""
        status, _, value = api_json(self.base, path, data=data, cookie=cookie, marked=data is not None)
        self.assertIn(status, (200, 201), path)
        return value

    def scope_from_documents(self, product, revision, mobile=False):
        """Sign in from an empty browser and select a printed revision by its visible business label."""
        ctx = self.browser.new_context(locale="en-US", viewport={"width": 390 if mobile else 1280, "height": 844},
                                       color_scheme="dark" if mobile else "light")
        self.addCleanup(ctx.close)
        page = ctx.new_page()
        sign_in(page, self.base + "/", reader=True)
        docs = page.get_by_role("table", name="Documents", exact=True)
        docs.get_by_role("link", name="SYNTH-ROTOR-01 Invented rotor - Engineering BOM", exact=True).press("Enter")
        started = datetime.now(timezone.utc).date().isoformat()
        page.get_by_role("link", name=re.compile(re.escape(product) + ".*" + revision)).press("Enter")
        expect(page.get_by_role("heading", name=product + " · Rev " + revision, exact=True)).to_be_visible()
        params = parse_qs(urlsplit(urlsplit(page.url).fragment).query)
        self.assertEqual((params["bomReceiptId"], params["productKey"], params["revision"]),
                         ([self.bom], [product], [revision]))
        expect(page.get_by_role("button", name="Run value tracker")).to_have_count(0)
        expect(page.locator("time[datetime='2026-11-01']").first).to_be_visible()
        days = {started, datetime.now(timezone.utc).date().isoformat()}
        expect(page.locator(",".join(f"time[datetime='{day}']" for day in days)).first).to_be_visible()
        basis_cell = "A12" if product == R1 else "A6"
        expect(page.get_by_role("link", name=re.compile(basis_cell + "$")).first).to_be_visible()
        return page

    def inspect_gap(self, page, product, count, line, part, row, priority=True, native_back=False):
        """Inspect a named material, its recorded vs possible evidence and its real cell; return to the same CTA."""
        table = page.get_by_role("table", name=f"Inputs ({count})", exact=True)
        expect(table.get_by_role("row")).to_have_count(count + 1)
        label = f"Inspect material evidence for {line} · {part}"
        action = (page.get_by_role("region", name=re.compile("Highest-value origin gap")).get_by_role("link", name=label)
                  if priority else table.get_by_role("row").filter(has_text=part).get_by_role("link", name=label))
        prior = page.url
        with page.expect_response(lambda r: urlsplit(r.url).path.endswith("/observations") and
                                  "rowKey" in parse_qs(urlsplit(r.url).query)) as observed:
            action.press("Enter")
        result = observed.value
        self.assertEqual(result.status, 200)
        payload = result.json()
        expected_hash = parse_qs(urlsplit(result.url).query).get("sourceFingerprint", [])
        self.assertEqual(expected_hash, [payload["sourceFingerprint"]])
        self.assertRegex(expected_hash[0], r"^[0-9a-f]{64}$")
        record, = payload["items"]
        self.assertEqual((record["locator"]["sheet"], record["locator"]["row"]), (product, row))
        expect(page.get_by_role("heading", name=part, exact=True)).to_be_visible()
        expect(page.get_by_role("heading", name="Recorded links")).to_be_visible()
        expect(page.get_by_role("heading", name="Possible matches")).to_be_visible()
        return_link = page.get_by_role("link", name="Back to value tracker", exact=True)
        expect(return_link).to_be_visible()
        if native_back:
            page.go_back()
        else:
            page.get_by_role("link", name=f"{product} · G{row}", exact=True).first.press("Enter")
            sheet = page.locator("summary").filter(has_text=product).locator("..")
            cell = sheet.get_by_role("rowheader", name=f"G{row}", exact=True)
            expect(cell).to_be_focused()
            literal = "120" if product == R2 else "689.8" if row == 4 else "80"
            expect(cell.locator("..").get_by_role("cell", name=literal, exact=True)).to_be_visible()
            page.get_by_role("link", name="Back to business reading", exact=True).press("Enter")
            return_link.press("Enter")
        expect(action).to_be_focused()
        if native_back:
            expect(page).to_have_url(prior)
        else:
            returned, original = [urlsplit(urlsplit(url).fragment) for url in (page.url, prior)]
            self.assertEqual(returned.path, original.path)
            now, then = parse_qs(returned.query), parse_qs(original.query)
            for key, expected in {"focus": "priority" if priority else "material", "focusRow": record["rowKey"],
                                  "focusVersion": str(payload["projectionVersion"]),
                                  "focusFingerprint": expected_hash[0]}.items():
                self.assertEqual(now.pop(key), [expected])
                then.pop(key, None)
            self.assertEqual(now, then, "Do not lose, replace or add user-selected source or revision parameters.")

    def test_discover_ranked_gap_and_keep_source_context_across_review_and_link(self):
        """Separate zero, review-only, explicit source link and neighboring revision in the rendered tracker."""
        page = self.scope_from_documents(R1, "R1")
        writes = []
        page.on("request", lambda r: writes.append(r.method) if r.method != "GET" and "/api/" in r.url else None)
        expect(page.get_by_text(re.compile("not regional value content", re.I))).to_be_visible()
        self.inspect_gap(page, R1, 7, "10", "SYN-FLANGE", 4)
        bom = decisions(self.request, self.admin, self.bom, review_row(self.request, self.reader, self.bom, R1, 4), IDENTITY)
        declaration = decisions(self.request, self.admin, self.declaration,
                                review_row(self.request, self.reader, self.declaration, CERTIFICATE_SHEET, 2), DECLARATION)
        page.reload()
        self.inspect_gap(page, R1, 7, "10", "SYN-FLANGE", 4, native_back=True)
        baseline = self.request(self.admin, "/api/product-lines", dict(operationId=str(uuid4()),
                                reason="Inspected synthetic BOM identity", source=bom))
        self.request(self.admin, "/api/product-lines/" + baseline["id"] + "/links", dict(operationId=str(uuid4()),
                     reason="Selected the matching synthetic filed declaration", source=declaration))
        page.reload()
        expect(page.get_by_text("68.98%", exact=True).first).to_be_visible()
        expect(page.get_by_text("31.02%", exact=True).first).to_be_visible()
        self.inspect_gap(page, R1, 7, "20", "SYN-PIN", 5)
        self.inspect_gap(page, R1, 7, "10", "SYN-FLANGE", 4, priority=False, native_back=True)
        mobile = self.scope_from_documents(R2, "R2", mobile=True)
        self.inspect_gap(mobile, R2, 1, "10", "SYN-FLANGE", 4)
        self.assertEqual(writes, [], "Reading a gap or source must not mutate any business record.")


if __name__ == "__main__":
    unittest.main(verbosity=2)
