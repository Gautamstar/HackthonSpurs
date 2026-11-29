"""Cross-receipt product proof: real browser, gateway, API, native worker and PostgreSQL."""
import os
import re
import time
import unittest
import uuid

from playwright.sync_api import expect, sync_playwright

from product_proof_browser import review_row, signed_page, submit, summaries
from product_proof_boundaries import verify_duplicate, verify_public_boundary, verify_serialization, verify_wrong_lot
from product_proof_fixture import login, upload, workspace
from workspace_client import api_json


class ProductProof(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start only an offline, disposable workspace; never use an existing address or credentials."""
        cls.base, compose = workspace(cls.addClassCleanup)
        cls.compose = staticmethod(compose)
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def api(self, path, data=None, cookie=None, wanted=(200,)):
        """Call the real workspace with the given identity and require an allowed HTTP status."""
        status, _, body = api_json(self.base, path, data=data, cookie=cookie or self.admin)
        self.assertIn(status, wanted, (path, body))
        return body

    def test_review_disagreement_reliance_and_reopen(self):
        """Two reviewed XLSX sources disagree; reliance survives restart but not a changed source head."""
        self.admin = login(self.base)
        page = signed_page(self.browser, self.base, self.admin)
        self.addCleanup(page.context.close)
        docs = [submit(page, self.base, code, f"synthetic-{i}.xlsx")
                for i, code in enumerate(("7318.15", "7326.90"))]
        rows = [summaries(self.base, self.admin, doc) for doc in docs]
        page.context.close()
        page = signed_page(self.browser, self.base, self.admin)
        self.addCleanup(page.context.close)
        inventory = self.api("/api/documents?limit=1")
        second = self.api("/api/documents?limit=1&offset=" + str(inventory["nextOffset"]))
        self.assertEqual({inventory["items"][0]["id"], second["items"][0]["id"]}, set(docs))
        unreviewed = upload(self.base, self.admin, "interleaved-unreviewed.xlsx", "8544.42")
        cursor = inventory["nextCursor"]
        stable = self.api("/api/documents?limit=1&cursor=" + cursor)
        self.assertEqual(stable["items"], second["items"])
        self.assertNotIn(unreviewed, [item["id"] for item in stable["items"]])
        self.api("/api/documents?cursor=" + cursor + "&offset=0", wanted=(400,))
        for i, (doc, row) in enumerate(zip(docs, rows)):
            review_row(page, self.base, doc, row, "7326.91" if i else None)
        page.goto(self.base + "/#/products")
        page.get_by_role("link", name="Product lines", exact=True).click()
        page.get_by_role("button", name="Create a baseline").click()
        page.get_by_role("combobox", name=re.compile("Baseline source")).select_option("manual")
        for label, value in [("Product identifier", "PROD-42"), ("Line identifier", "LINE-1"),
                             ("Part identifier", "PART-7"), ("Lot identifier", "LOT-A"),
                             ("Supplier identifier", "SUP-9"), ("Suggested HS classification", "7318.15"),
                             ("Baseline reason", "Reference from synthetic purchase specification")]:
            page.get_by_label(label, exact=True).fill(value)
        with page.expect_response(lambda r: r.request.method == "POST" and r.url.endswith("/api/product-lines")) as created:
            page.get_by_role("button", name="Save baseline", exact=True).click()
        self.assertEqual(created.value.status, 200, created.value.text())
        line = created.value.json()
        path = "/api/product-lines/" + line["id"]
        empty = self.api(path)
        self.assertFalse(any(c["status"] == "conflict" for c in empty["comparisons"]))
        for doc in docs:
            page.get_by_role("button", name="Link a source", exact=True).click()
            page.locator(f'button[data-receipt-id="{doc}"]').click()
            page.locator('button[data-source-row="2"]').click()
            page.get_by_label("Link reason", exact=True).fill("Verified native table row")
            with page.expect_response(lambda r: r.request.method == "POST" and r.url.endswith("/links")) as linked:
                page.get_by_role("button", name="Save source link", exact=True).click()
            self.assertEqual(linked.value.status, 200, linked.value.text())
        detail = self.api(path)
        conflicts = [c for c in detail["comparisons"] if c["status"] == "conflict"]
        self.assertEqual([c["field"] for c in conflicts], ["suggestedHs"])
        comparison = conflicts[0]
        self.assertEqual({s["value"] for s in comparison["sources"]}, {"7318.15", "7326.91"})
        selected = next(s for s in comparison["sources"] if s["documentId"] == docs[1])
        cited = self.api(f'/api/documents/{docs[1]}/reviews/{selected["assertionId"]}')
        self.assertEqual(cited["source"]["rawValue"], "7326.90")
        self.assertEqual(cited["source"]["evidence"][0]["locator"]["range"], "F2")
        self.assertTrue(cited["latestDecision"]["actorId"] and cited["latestDecision"]["decidedAt"])
        # Products is reached without a receipt deep link or browser bookmarks.
        page.goto(self.base + "/#/products")
        page.get_by_role("link", name="Product lines", exact=True).click()
        page.locator(f'a[href="#/products/line/{line["id"]}"]').click()
        expect(page.get_by_text("7326.91", exact=False).first).to_be_visible()
        reader = login(self.base, reader=True)
        panel = page.locator('[data-product-field="suggestedHs"]')
        expect(panel.locator('option[value="keep_baseline"]')).to_have_js_property("disabled", True)
        expect(panel.locator('option[value="rely_on_source"]')).to_have_js_property("disabled", False)
        for doc in docs:
            cite = panel.locator(f'a[href*="/documents/{doc}"]').first
            expect(cite).to_be_visible()
            self.assertIn("F2", cite.get_attribute("href"))
            original = page.context.new_page()
            original.goto(self.base + "/" + cite.get_attribute("href"))
            expect(original.locator('[data-reading-cell="F2"]')).to_be_focused()
            expect(original.locator('tr').filter(has=original.locator('[data-reading-cell="F2"]'))).to_contain_text(
                "7318.15" if doc == docs[0] else "7326.90")
            original.close()
        panel.get_by_role("combobox", name=re.compile("Reliance action")).select_option("rely_on_source")
        panel.get_by_role("combobox", name=re.compile("Source to rely on")).select_option(selected["assertionId"])
        panel.get_by_label("Reliance reason", exact=True).fill("Checked against the synthetic drawing")
        with page.expect_response(lambda r: r.request.method == "POST" and r.url.endswith("/reliance")) as response:
            panel.get_by_role("button", name="Save reliance decision", exact=True).click()
        self.assertEqual(response.value.status, 200, response.value.text())
        decision = response.value.request.post_data_json
        saved = response.value.json()
        self.api(path + "/reliance", decision, reader, wanted=(403,))
        self.assertEqual(self.api(path + "/reliance", decision, wanted=(200, 201)), saved)
        self.api(path + "/reliance", dict(decision, operationId=str(uuid.uuid4())), wanted=(409,))
        self.compose("restart", "api")
        for _ in range(80):
            try:
                reader = login(self.base, reader=True)
                break
            except (ValueError, OSError, AssertionError):
                time.sleep(.5)
        again = self.api(path, cookie=reader)
        current = next(c for c in again["comparisons"] if c["field"] == "suggestedHs")
        self.assertEqual(current["decision"]["operationId"], saved["operationId"])
        page2 = signed_page(self.browser, self.base, reader)
        self.addCleanup(page2.context.close)
        page2.goto(self.base + "/#/products")
        page2.get_by_role("link", name="Product lines", exact=True).click()
        page2.locator(f'a[href="#/products/line/{line["id"]}"]').click()
        expect(page2.get_by_text(decision["reason"], exact=False).first).to_be_visible()
        self.admin = login(self.base)
        self.api(f'/api/documents/{docs[1]}/reviews/{selected["assertionId"]}/decisions',
                 dict(operationId=str(uuid.uuid4()), expectedVersion=1, action="reject",
                      reason="Withdrawn after reinspection"), wanted=(200, 201))
        after = self.api(path)
        stale = next(c for c in after["comparisons"] if c["field"] == "suggestedHs")
        self.assertIsNone(stale.get("decision"))
        page2.reload()
        reopened = page2.locator('[data-product-field="suggestedHs"]')
        expect(reopened).to_contain_text("The evidence changed.")
        self.assertFalse(any(s["assertionId"] == selected["assertionId"] for s in stale["sources"]))
        history = reopened.locator("details.receipt-review__history")
        history.get_by_text("Product reliance history", exact=True).click()
        expect(history.locator("[data-product-claim-id]")).to_have_count(2)
        relied_on = history.get_by_role("link", name=re.compile("^Source relied on in this decision:"))
        expect(relied_on).to_have_count(1)
        expect(relied_on).to_be_visible()
        expect(relied_on).to_have_accessible_name("Source relied on in this decision: reviewed assertion, version 1")
        expect(relied_on).to_have_attribute("href", f'#/review/{docs[1]}/assertion/{selected["assertionId"]}')
        historical_claim = history.locator(f'[data-product-claim-id="{selected["assertionId"]}"]')
        expect(historical_claim).to_contain_text("7326.91")
        expect(historical_claim.get_by_role("link", name=re.compile(r"^Open source at .+ F2$"))).to_have_attribute(
            "href", re.compile(rf"^#/documents/{docs[1]}/cell\?.*[?&]range=F2$"))
        self.assertNotEqual(stale["revision"], comparison["revision"])
        self.assertEqual([v["operationId"] for v in stale["history"]], [saved["operationId"]])
        self.assertEqual(after["line"], detail["line"])
        verify_wrong_lot(self, path)
        verify_serialization(self, path, stale["revision"])
        page2.reload()
        history.get_by_text("Product reliance history", exact=True).click()
        expect(history.get_by_text("Keep unresolved", exact=True).first).to_be_visible()
        expect(relied_on).to_have_count(0)
        history.get_by_role("button", name="Load earlier decisions").click()
        expect(relied_on).to_have_count(1)
        expect(relied_on).to_have_attribute("href", f'#/review/{docs[1]}/assertion/{selected["assertionId"]}')
        verify_duplicate(self, path)
        verify_public_boundary(self, decision["reason"])


if __name__ == "__main__":
    unittest.main()
