"""Check private dashboard scope selection and source-bound financial data in the compiled app."""
import os
from urllib.parse import parse_qs, urlsplit
import unittest

from playwright.sync_api import expect, sync_playwright

from proof_case_browser_stub import BASE, CREATED, DIST, MATERIAL, SECOND
from workspace_automation_fixture import CERTIFICATES, PRODUCTS, AutomationFixture

TRACKER = "/api/product-lines/tracker"
SOURCE = dict(documentId=MATERIAL, sheet="Invented", cells=["A3"])


def revision(doc=MATERIAL, product="SYN-BOM", rev="R2"):
    """Publish exact normalized keys with different original literals, as a real product row does."""
    fields = [dict(field=field, normalized=value, literal=literal, status="candidate")
              for field, value, literal in [("productId", product, f"Engineering BOM: {product}"),
                                            ("revision", rev, f"Drawing: X-14 / Rev: {rev}")]]
    return dict(documentId=doc, id=f"{doc}/{rev}", kind="product_revision", scopeKey=f"{product}/4",
                mediaType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                locator=dict(kind="cells", sheet="Invented", range="A4"), createdAt=CREATED, fields=fields)


def tracker():
    """Provide distinct origin values and date citations; no price is invented by the dashboard."""
    return dict(productKey="SYN-BOM", revision="R2", bomReceiptId=MATERIAL, costingReceiptId=None,
                costCompatibility="not_selected", currency="CAD", denominatorComplete=True,
                totalValue=100, knownValue=100, regionalValue=30, nonRegionalValue=20, unknownOriginValue=50,
                evidenceCoveragePercent=50, regionalEvidencePercent=30, lines=[], issues=[],
                costedLineCount=3, missingCostLineCount=0, asOf="2026-11-29",
                costBasisDate=dict(date="2026-11-28", source=SOURCE))


class FinancialFixture(AutomationFixture):
    def __init__(self, *, rows=None, more=False, payload=None):
        """Configure one first page of product choices and one private tracker response."""
        super().__init__("reader")
        self.rows = rows if rows is not None else [revision()]
        self.more = more
        self.tracker = payload or tracker()
        self.tracker_queries = []

    def respond(self, route):
        """Use existing synthetic infrastructure for all requests outside the exact dashboard fixtures."""
        url = urlsplit(route.request.url)
        if url.netloc == urlsplit(BASE).netloc and route.request.method == "GET":
            if url.path == PRODUCTS:
                self.requests.append(("GET", url.path, url.query))
                return route.fulfill(json=dict(items=self.rows, nextCursor="not-loaded" if self.more else None))
            if url.path == CERTIFICATES:
                return route.fulfill(json=dict(items=[dict(id="first-scope")], nextCursor=None))
            if url.path == TRACKER:
                self.tracker_queries.append(parse_qs(url.query))
                return route.fulfill(json=self.tracker)
        return super().respond(route)


class WorkspaceFinancialUi(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Use only the local compiled frontend and Chromium, never a live workspace or provider."""
        assert (DIST / "index.html").is_file(), "Build the product frontend first."
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def open(self, fixture):
        """Open the dashboard on a narrow display; all asset and API requests are intercepted."""
        context = self.browser.new_context(locale="en-US", viewport=dict(width=390, height=844), service_workers="block")
        self.addCleanup(context.close)
        context.route("**/*", fixture.respond)
        page = context.new_page()
        page.goto(BASE + "/#/workspace")
        return page, page.get_by_role("region", name="Material value and origin evidence")

    def test_sole_bound_bom_and_catalog_limits(self):
        """Autoload the one exact source, partition costs and show true counts or explicit lower bounds."""
        stub = FinancialFixture()
        page, finance = self.open(stub)
        for value in ["100 CAD", "30 CAD", "20 CAD", "50 CAD", "50%"]:
            expect(finance.get_by_text(value, exact=True)).to_be_visible()
        expect(finance.locator(".workspace-value__bar > span")).to_have_count(3)
        expect(finance.locator(".workspace-value__buckets [data-origin='unknown']")).to_contain_text("50 CAD")
        expect(finance.locator(".workspace-value__buckets [data-origin='non-regional']")).to_contain_text("20 CAD")
        expect(finance.locator("time[datetime='2026-11-28']")).to_be_visible()
        expect(finance.locator("a[href*='range=A3']")).to_be_visible()
        self.assertEqual(stub.tracker_queries, [dict(bomReceiptId=[MATERIAL], productKey=["SYN-BOM"], revision=["R2"])])
        catalog = page.get_by_role("region", name="Evidence catalog")
        expect(catalog.get_by_role("definition")).to_have_text(["1", "At least 6", "1", "0", "Not available"])

    def test_more_sources_need_a_choice_and_mismatches_show_no_values(self):
        """Never pick among other receipts or disclose a number scoped to the wrong source."""
        stub = FinancialFixture(rows=[revision(), revision(SECOND)], payload=tracker() | dict(bomReceiptId=SECOND))
        _, finance = self.open(stub)
        choices = finance.get_by_role("combobox")
        expect(choices.get_by_role("option")).to_have_count(3)
        self.assertEqual(stub.tracker_queries, [])
        choices.select_option(f"{MATERIAL}/R2")
        expect(finance.get_by_role("alert")).to_contain_text("does not match")
        expect(finance.get_by_text("100 CAD", exact=True)).to_have_count(0)
        expect(finance.locator(".workspace-value__bar")).to_have_count(0)

    def test_single_visible_source_is_not_unique_if_more_pages_exist(self):
        """Do not choose a revision merely because it appears alone on a truncated catalog."""
        stub = FinancialFixture(more=True)
        page, finance = self.open(stub)
        expect(finance.get_by_role("combobox").get_by_role("option")).to_have_count(2)
        expect(page.get_by_role("region", name="Evidence catalog").get_by_text("At least 1", exact=True)).to_be_visible()
        self.assertEqual(stub.tracker_queries, [])

    def test_incomplete_and_zero_denominators_do_not_create_coverage(self):
        """Distinguish a genuine zero scope from a denominator the selected BOM cannot provide."""
        cases = [
            (dict(denominatorComplete=False, totalValue=None), "No complete, comparable denominator", 0),
            (dict(totalValue=0, regionalValue=0, nonRegionalValue=0, unknownOriginValue=0),
             "A zero material denominator", 4),
        ]
        for values, note, zero_count in cases:
            with self.subTest(note=note):
                _, finance = self.open(FinancialFixture(payload=tracker() | values))
                expect(finance.get_by_role("status")).to_contain_text(note)
                expect(finance.get_by_text("Not calculable", exact=True)).to_be_visible()
                expect(finance.get_by_text("0 CAD", exact=True)).to_have_count(zero_count)
                expect(finance.locator(".workspace-value__bar")).to_have_count(0)


if __name__ == "__main__":
    unittest.main()
