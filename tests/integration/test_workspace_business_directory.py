"""Real browser checks for private business discovery, exact scopes and in-tab return."""
import os
from pathlib import Path
import re
import time
import unittest
from urllib.parse import parse_qs, urlsplit
import uuid

from playwright.sync_api import expect, sync_playwright

from certificate_origin_directory import identical_scope_certificates, observe_origin_choices
from document_fixtures import form
from origin_vault_fixtures import XLSX, ambiguous_book, certificates, clean_bom
from product_proof_fixture import login, workspace
from test_workspace_tour import sign_in
from workspace_client import REQUEST_HEADER, api_json, call

CSV = "text/csv"
PARTS = [f"SYN-TABLE-{i:02}" for i in range(30)]


def publish(base, cookie, name, media_type, data):
    """Admit invented bytes and wait for the real local observation terminal run."""
    body, content_type = form([("file", name, media_type, data)])
    status, _, receipt = call(base, "/api/documents", body,
                              {"Cookie": cookie, "Content-Type": content_type, **REQUEST_HEADER,
                               "Idempotency-Key": str(uuid.uuid4())})
    assert status == 202, status
    receipt_id = receipt["id"]
    for _ in range(100):
        status, _, result = api_json(base, f"/api/documents/{receipt_id}/observations", cookie=cookie)
        assert status == 200, status
        if result["status"] in {"available", "partial", "unclassified", "unavailable"}:
            assert result["readingState"] == "Completed" and result["rowCount"] > 0, result["status"]
            return receipt_id
        time.sleep(.2)
    raise AssertionError("The synthetic observation did not publish in time.")


def result_for(response, collection):
    """Match a real server list response for the requested collection, independent of the query string."""
    return urlsplit(response.url).path == f"/api/workspace/evidence/{collection}" and response.request.method == "GET"


class WorkspaceBusinessDirectory(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start a disposable loopback stack backed by PostgreSQL and real local readers."""
        cls.base, _ = workspace(cls.addClassCleanup)
        cookie = login(cls.base)
        table = "Part,Qty,Unit\r\n" + "\r\n".join(part + ",2,EA" for part in PARTS)
        cls.csv = publish(cls.base, cookie, "synthetic-materials.csv", CSV, table.encode())
        cls.bom = publish(cls.base, cookie, "synthetic-two-scopes.xlsx", XLSX, clean_bom())
        publish(cls.base, cookie, "synthetic-declarations.xlsx", XLSX, certificates())
        publish(cls.base, cookie, "synthetic-ambiguous.xlsx", XLSX, ambiguous_book())
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def page(self, reader=True, suffix="/", **context_options):
        """Sign into a clean browser through its real authorization form using the chosen fixture role."""
        ctx = self.browser.new_context(locale="en-US", **context_options)
        self.addCleanup(ctx.close)
        page = ctx.new_page()
        sign_in(page, self.base + suffix, reader=reader)
        return page

    def capture(self, page, name):
        """Save only explicitly requested screenshots of synthetic fixtures to ignored storage."""
        if os.environ.get("SPURS_DIRECTORY_CAPTURE") == "1":
            target = Path(".local/workspace-business-directory")
            target.mkdir(parents=True, exist_ok=True)
            page.screenshot(path=target / f"{name}.png")

    def test_reader_default_and_seven_collections_to_exact_bom(self):
        """Reach private tables without the tour or uploads, and open an exact revision without a picker."""
        page = self.page(viewport={"width": 1280, "height": 800}, color_scheme="dark")
        docs = page.get_by_role("table", name="Documents", exact=True)
        expect(docs).to_be_visible()
        expect(docs.get_by_text("Bill of materials", exact=True)).to_be_visible()
        declarations = docs.get_by_role("link", name="Supplier Declaration", exact=True)
        expect(declarations).to_have_count(2)
        declaration_rows = docs.get_by_role("row").filter(has=page.get_by_role("link", name="Supplier Declaration", exact=True))
        expect(declaration_rows.get_by_text("Reading available · provisional", exact=True)).to_be_visible()
        expect(declaration_rows.get_by_text("Some information could not be read or identified", exact=True)).to_be_visible()
        expect(page.get_by_role("button", name="Add a document", exact=True)).to_have_count(0)
        self.capture(page, "desktop-documents")
        sidebar = page.get_by_role("navigation", name="Main", exact=True)
        for title, collection in [("Reading results", "results"), ("Products", "products"), ("Materials", "materials"),
                                  ("Suppliers", "suppliers"), ("Certificates", "certificates"), ("Exceptions", "exceptions")]:
            with page.expect_response(lambda r: result_for(r, collection)) as response:
                sidebar.get_by_role("link", name=title, exact=True).click()
            self.assertEqual(response.value.status, 200)
            self.assertTrue(response.value.json()["items"], collection)
            expect(page.get_by_role("table", name=title, exact=True)).to_be_visible()
        sidebar.get_by_role("link", name="Documents", exact=True).click()
        docs.get_by_role("link", name="SYNTH-ROTOR-01 Invented rotor - Engineering BOM", exact=True).click()
        expect(page).to_have_url(re.compile(re.escape(self.bom) + "/fiche$"))
        expect(page.get_by_role("heading", name="What we read")).to_be_visible()
        revision = page.get_by_role("link", name=re.compile(r"SYNTH-ROTOR-01.*R1"))
        expect(revision).to_be_visible()
        with page.expect_response(lambda r: urlsplit(r.url).path == "/api/product-lines/tracker") as tracked:
            revision.click()
        self.assertEqual(tracked.value.status, 200)
        options = parse_qs(urlsplit(tracked.value.url).query)
        self.assertEqual((options["bomReceiptId"], options["productKey"], options["revision"]),
                         ([self.bom], ["SYNTH-ROTOR-01"], ["R1"]))
        expect(page.get_by_role("heading", name="SYNTH-ROTOR-01 · Rev R1", exact=True)).to_be_visible()
        expect(page.get_by_role("button", name="Run value tracker", exact=True)).to_have_count(0)

    def test_global_query_cursor_and_cited_return_in_mobile_reader(self):
        """Find a row beyond page one, inspect an exact CSV cell, and restore page, search and focus."""
        suffix = f"/#/materials?documentId={self.csv}"
        page = self.page(suffix=suffix, viewport={"width": 390, "height": 844},
                         is_mobile=True, has_touch=True, color_scheme="light")
        table = page.get_by_role("table", name="Materials", exact=True)
        search = page.get_by_role("searchbox", name="Search", exact=True)
        apply = page.get_by_role("button", name="Apply filters")
        expect(table).to_be_visible()
        search.fill("SYN-TABLE")
        page.get_by_role("combobox", name="Sort", exact=True).select_option("name")
        with page.expect_response(lambda r: result_for(r, "materials")) as searched:
            apply.click()
        self.assertEqual(parse_qs(urlsplit(searched.value.url).query)["q"], ["SYN-TABLE"])
        expect(table.get_by_role("rowheader")).to_have_count(25)
        expect(table.get_by_role("link", name=PARTS[-1], exact=True)).to_have_count(0)
        with page.expect_response(lambda r: result_for(r, "materials")) as next_page:
            page.get_by_role("button", name="Next page", exact=True).click()
        self.assertIn("cursor", parse_qs(urlsplit(next_page.value.url).query))
        expect(table.get_by_role("rowheader")).to_have_text([
            re.compile(re.escape(part)) for part in PARTS[25:]
        ])
        expect(page.get_by_text("Page 2", exact=True)).to_be_visible()
        self.assertEqual(page.evaluate("document.documentElement.scrollWidth"), page.evaluate("innerWidth"))
        self.capture(page, "mobile-scoped-materials")
        row = table.get_by_role("link", name=PARTS[-1], exact=True)
        row.press("Enter")
        expect(page.get_by_text("Selected source row", exact=False)).to_be_visible()
        page.get_by_role("link", name="Row 31, column 1", exact=True).first.click()
        expect(page).to_have_url(re.compile(r"/csv/31\?column=1&"))
        citation = page.get_by_role("region", name="Cited location", exact=True)
        expect(citation).to_contain_text(PARTS[-1])
        expect(citation).to_be_focused()
        page.get_by_role("link", name="Back to business reading").click()
        expect(page.get_by_text("Selected source row", exact=False)).to_be_visible()
        page.get_by_role("link", name="Back to Materials").click()
        expect(row).to_be_focused()
        expect(search).to_have_value("SYN-TABLE")
        expect(page.get_by_text("Page 2", exact=True)).to_be_visible()
        row.press("Enter")
        expect(page).to_have_url(re.compile(r"/fiche\?rowKey="))
        page.go_back(wait_until="commit")
        expect(row).to_be_focused()
        search.fill(PARTS[-1])
        with page.expect_response(lambda r: result_for(r, "materials")) as one:
            apply.click()
        self.assertNotIn("cursor", parse_qs(urlsplit(one.value.url).query))
        expect(table.get_by_role("link", name=PARTS[-1], exact=True)).to_be_visible()
        expect(table.get_by_role("rowheader")).to_have_count(1)

    def test_one_upload_opens_its_provisional_result_without_reselection(self):
        """One authorized local submission goes to its own fiche and progresses to visible output."""
        page = self.page(reader=False)
        expect(page.get_by_role("heading", level=1, name="Documents")).to_be_visible()
        page.get_by_role("button", name="Add a document", exact=True).click()
        page.locator("input[type=file]").set_input_files(
            {"name": "invented-new.csv", "mimeType": CSV, "buffer": b"Part,Qty,Unit\r\nSYN-NEW-RECEIPT,2,EA"})
        with page.expect_response(lambda r: urlsplit(r.url).path == "/api/documents" and r.request.method == "POST") as uploaded:
            page.get_by_role("button", name="Upload document locally", exact=True).click()
        self.assertEqual(uploaded.value.status, 202)
        self.assertNotIn("x-ocr-provider", uploaded.value.request.headers)
        document = uploaded.value.json()["id"]
        expect(page).to_have_url(re.compile(re.escape(document) + "/fiche$"))
        expect(page.get_by_text("SYN-NEW-RECEIPT", exact=False).first).to_be_visible(timeout=30000)
        expect(page.locator("input[type=file]")).to_have_count(0)

    def test_same_part_certificates_can_be_chosen_by_the_printed_origin(self):
        """A reader chooses by the reported country, not the worksheet address, without guessing a missing origin."""
        publish(self.base, login(self.base), "synthetic-same-part.xlsx", XLSX, identical_scope_certificates())
        page = self.page(viewport={"width": 390, "height": 844}, is_mobile=True, has_touch=True, color_scheme="dark")
        expect(page.get_by_role("heading", level=1, name="Documents", exact=True)).to_be_visible()
        writes = []
        page.on("request", lambda r: writes.append(r.method) if "/api/" in r.url and r.method != "GET" else None)
        observe_origin_choices(page, self.capture)
        self.assertEqual(writes, [])


if __name__ == "__main__":
    unittest.main()
