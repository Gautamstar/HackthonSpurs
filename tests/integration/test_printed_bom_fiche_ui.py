"""Verify the signed-in printed BOM landing filter with invented receipts and no network access."""
import os
import unittest
from urllib.parse import parse_qs, urlsplit

from playwright.sync_api import expect, sync_playwright

from fiche_articles_fixture import BASE, CREATED, DOC, OBS, RESULTS, InvoiceArticleFixture


class PrintedTableFixture(InvoiceArticleFixture):
    """Serve a mixed publication containing original lines and independently cited BOM components."""

    def respond(self, route):
        """Return scoped material pages and retain raw lines when the user clears the default filter."""
        path = urlsplit(route.request.url)
        if path.path not in (OBS, RESULTS, "/api/workspace/evidence/materials"):
            return super().respond(route)
        raw, template = self.invoice_rows()
        items = []
        for number in range(1, 10):
            code = f"SYN-PIN-{number}"
            fields = [dict(field=key, literal=value, normalized=value, status="candidate", unit=unit,
                           evidence=template["fields"][0]["evidence"]) for key, value, unit in
                      [("partId", code, None), ("description", "Invented pin", None),
                       ("quantity", "2.00", "kg"), ("unit", "kg", None), ("supplier", "Sample vendor", None)]]
            items.append(template | dict(id=f"item-{number}", label=code,
                         rowKey=f"page/1/{number}/" + ("printed-bom-component" if number > 4 else "legacy"), fields=fields))
        query = parse_qs(path.query)
        if path.path == OBS:
            return route.fulfill(json=dict(documentId=DOC, readingState="Completed", status="partial",
                failureCode=None, mediaType="application/pdf", sendToOcr=True, originalDownloadAllowed=False,
                createdAt=CREATED, projectionVersion=1, sourceFingerprint="2"*64, readerVersion="synthetic",
                issues=[], observedRows=27, rowCount=27, fieldCount=45, items=raw[:10], nextCursor="x"*32))
        assert query["documentId"] == [DOC]
        if path.path != RESULTS:
            return route.fulfill(json=dict(items=items[:int(query["limit"][0])], nextCursor=None))
        return route.fulfill(json=dict(items=items if query.get("kind") == ["material"] else raw + items, nextCursor=None))


class PrintedBomFicheUi(unittest.TestCase):
    def test_opens_with_nine_components_and_keeps_source_rows_accessible(self):
        """Show component data and print units exactly once while preserving access to original observations."""
        with sync_playwright() as driver:
            browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
            context = browser.new_context(locale="en-US", service_workers="block")
            context.route("**/*", PrintedTableFixture().respond)
            page = context.new_page()
            page.goto(f"{BASE}/#/documents/{DOC}/fiche")
            rows = page.locator(".article-results__table tbody tr")
            expect(rows).to_have_count(9)
            expect(page.locator("select[name=kind]")).to_have_value("material")
            expect(rows.first).to_contain_text("SYN-PIN-1")
            expect(rows.last.locator("td").nth(2)).to_have_text("2.00 kg")
            page.locator("select[name=kind]").select_option("")
            page.locator(".directory__filters button[type=submit]").click()
            expect(rows).to_have_count(27)
            browser.close()


if __name__ == "__main__":
    unittest.main()
