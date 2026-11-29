"""Exercise the published React image and same-origin gateway with isolated offline providers."""
import hashlib
import json
import os
import re
import socket
import unittest

from playwright.sync_api import expect, sync_playwright

import test_document_api as api
from printed_fixtures import office, pdf
from workspace_client import ADMIN, PASSWORD


def is_document_upload(request):
    """Recognize an actual document submission request without examining its body."""
    return request.method == "POST" and request.url.endswith("/api/documents")


class FullStack(unittest.TestCase):
    def open_accepted_reading(self, page, base, response, provider=None):
        """Verify response and provider, then follow the new receipt's visible fiche link in page."""
        self.assertEqual(response.status, 202)
        self.assertEqual(response.request.headers.get("x-ocr-provider"), provider)
        document = response.json()["id"]
        receipt = response.headers["location"]
        self.assertEqual(receipt, f"/api/documents/{document}")
        fiche = f"#/documents/{document}/fiche"
        expect(page).to_have_url(base + "/" + fiche)
        main = page.get_by_role("main")
        expect(main.get_by_role("heading", name="What we read", exact=True)).to_be_visible()
        expect(main.get_by_role("heading", name="Technical source reading", exact=True)).to_have_count(0)
        technical = main.get_by_role("link", name="Technical reading", exact=True)
        reading = f"#/documents/{document}/reading"
        expect(technical).to_have_attribute("href", reading)
        technical.click()
        expect(page).to_have_url(base + "/" + reading)
        expect(main.get_by_role("heading", name="Technical source reading", exact=True)).to_be_visible()
        return document, receipt

    def return_to_documents(self, page, base, document):
        """Follow the current technical receipt's back links to its fiche and the Documents collection."""
        links = page.get_by_role("navigation", name="Evidence navigation")
        links.get_by_role("link", name="Back to business reading", exact=True).click()
        expect(page).to_have_url(f"{base}/#/documents/{document}/fiche")
        links.get_by_role("link", name="Back to Documents", exact=True).click()
        expect(page).to_have_url(base + "/#/documents")

    def open_index_citation(self, page, base, document):
        """Use indexed search from this receipt and open its exact first-page citation."""
        search = page.get_by_role("link", name="Search this document", exact=True)
        expect(search).to_be_visible(timeout=30000)
        expect(search).to_have_attribute("href", f"#/search/{document}")
        search.click()
        expect(page).to_have_url(f"{base}/#/search/{document}")
        page.get_by_role("searchbox", name="Search query", exact=True).fill("Rendered page 1")
        with page.expect_response(lambda r: r.url.endswith("/api/search") and r.request.method == "POST") as result:
            page.get_by_role("button", name="Search", exact=True).click()
        self.assertEqual(result.value.status, 200)
        self.assertEqual(result.value.request.post_data_json["documentId"], document)
        citation = page.get_by_role("link", name="Open reading · Page 1", exact=True)
        expect(citation).to_have_attribute("href", f"#/documents/{document}/page/1")
        citation.click()
        expect(page).to_have_url(f"{base}/#/documents/{document}/page/1")

    def test_gateway_to_persisted_result(self):
        """Use the real gateway, then recreate its containers and verify the same session and originals."""
        files = ["compose.full.yaml", "tests/integration/compose.test-base.yaml",
                 "tests/integration/compose.ocr-test.yaml", "tests/integration/compose.embedding-test.yaml"]
        if os.environ.get("SPURS_TEST_SUBNET"):
            files.append("compose.subnet.yaml")
        previous = api.ENV.copy()
        self.addCleanup(api.ENV.update, previous)
        self.addCleanup(api.ENV.clear)
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = str(sock.getsockname()[1])
        api.ENV.update(COMPOSE_FILE=os.pathsep.join(files), COMPOSE_PROFILES="", WEB_PORT=port,
                       SPURS_SUBNET=os.environ.get("SPURS_TEST_SUBNET", ""),
                       SPUR_API_KEY="unused-test-only", SPUR_OCR_MODEL="offline-test",
                       SPUR_OCR_ENDPOINT="https://unused.invalid", SPUR_EMBEDDINGS_ENABLED="true",
                       SPUR_BASE_URL="http://embedding-stub:8080/v1", SPUR_EMBED_MODEL="test-model",
                       SPUR_EMBED_VERSION="test-v1", SPUR_EMBED_DIMENSIONS="3")
        self.addCleanup(api.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
        services = json.loads(api.compose("config", "--format", "json", capture=True))["services"]
        for name in ("web", "api", "postgres", "workbook-worker", "pdf-worker",
                     "spur-worker", "spur-index-worker", "spur-reader"):
            self.assertEqual(services[name]["restart"], "unless-stopped")
            if name != "web":
                self.assertFalse(services[name].get("ports"))
        self.assertEqual(services["web"]["ports"][0]["host_ip"], "127.0.0.1")
        api.compose("up", "--build", "-d", "--wait", "--wait-timeout", "120")
        base = "http://127.0.0.1:" + port
        with sync_playwright() as driver:
            browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
            page = browser.new_page(locale="en-US")
            page.goto(base + "/#/documents")
            page.get_by_label("Username").fill(ADMIN)
            page.get_by_label("Password", exact=True).fill(PASSWORD)
            page.get_by_role("button", name="Sign in").click()
            tour = page.get_by_role("button", name="Start the guided tour", exact=True)
            expect(tour).to_be_visible()
            dialog = page.get_by_role("dialog")
            expect(dialog).to_have_count(0)
            tour.click()
            expect(dialog.get_by_role("heading", name="Workspace at a glance")).to_be_visible()
            dialog.get_by_role("button", name="Next", exact=True).click()
            dialog.get_by_role("button", name="Next", exact=True).click()
            expect(dialog.get_by_role("heading", name="Upload evidence")).to_be_visible()
            dialog.get_by_role("button", name="Skip tour", exact=True).click()
            expect(dialog).to_have_count(0)
            expect(tour).to_be_focused()
            expect(page).to_have_url(base + "/#/documents")
            submitted = []
            page.on("request", lambda r: submitted.append(r.headers.get("x-ocr-provider")) if is_document_upload(r) else None)
            media = {"name": "synthetic-invoice.pdf", "mimeType": "application/pdf", "buffer": pdf(1)}
            page.locator("#document-file").set_input_files(media)
            ocr = page.get_by_role("button", name="Upload and process", exact=True)
            expect(ocr).to_have_accessible_description(re.compile(r"sent to SPUR.*only when you submit", re.I))
            row = page.get_by_role("listitem").filter(has=page.get_by_text("synthetic-invoice.pdf", exact=True))
            expect(row).to_contain_text("External OCR · SPUR")
            self.assertEqual(submitted, [])
            with page.expect_response(lambda r: is_document_upload(r.request)) as upload:
                ocr.click()
            doc, receipt = self.open_accepted_reading(page, base, upload.value, provider="spur")
            transcript = page.get_by_role("textbox", name="OCR transcript · Page 1", exact=True)
            expect(transcript).to_have_value("Rendered page 1", timeout=45000)
            self.open_index_citation(page, base, doc)
            expect(transcript).to_have_value("Rendered page 1")
            expect(transcript).to_be_focused()
            self.assertEqual(page.request.get(base + receipt + "/index-status").json()["state"], "Completed")
            self.return_to_documents(page, base, doc)
            _, mime, book, _ = office("xlsx", '<row r="2"><c r="B2"><v>12.30</v></c><c r="C2"/>'
                                              '<c r="D2" t="inlineStr"><is><t>CAD</t></is></c></row>')
            page.locator("#document-file").set_input_files({"name": "synthetic-costs.xlsx", "mimeType": mime, "buffer": book})
            with page.expect_response(lambda r: is_document_upload(r.request)) as upload:
                page.get_by_role("button", name="Upload and process").click()
            workbook, workbook_receipt = self.open_accepted_reading(page, base, upload.value)
            self.assertEqual(submitted, ["spur", None])
            native = page.get_by_role("region", name="Native workbook evidence")
            expect(native.get_by_role("row", name="B2 12.30 number")).to_be_visible(timeout=30000)
            expect(native.get_by_role("row", name="D2 CAD text")).to_be_visible()
            expect(native.get_by_text("C2 · Empty")).to_be_visible()
            # Localize the view without translating stored evidence or changing its address.
            for language, region, kind in (("es", "Evidencia del libro original", "número"),
                                           ("fr", "Données du classeur original", "nombre")):
                page.locator(".user-card select").select_option(language)
                translated = page.get_by_role("region", name=region)
                expect(translated.get_by_role("row", name=f"B2 12.30 {kind}")).to_be_visible()
                expect(translated.get_by_role("rowheader", name="D2", exact=True)).to_be_visible()
                expect(translated.get_by_role("cell", name="CAD", exact=True)).to_be_visible()
            page.locator(".user-card select").select_option("en")
            self.assertEqual(page.request.get(base + workbook_receipt + "/index-status").json()["state"], "NotApplicable")
            # A loopback TLS edge overwrites X-Forwarded-Proto. Never print the cookie.
            edge = driver.request.new_context()
            auth = edge.post(base + "/api/auth/login", headers={"X-Forwarded-Proto": "https",
                                     "X-Workspace-Request": "1"}, data={"username": ADMIN, "password": PASSWORD})
            self.assertEqual(auth.status, 200)
            flags = auth.headers["set-cookie"].lower().split("; ")[1:]
            self.assertIn("secure", flags)
            self.assertIn("httponly", flags)
            edge.dispose()
            api.compose("down")  # Preserve both named volumes; restart with fresh containers.
            api.compose("up", "-d", "--wait", "--wait-timeout", "120")
            # The original browser session, receipt, original file and index survive replacement.
            page.reload()
            expect(native.get_by_role("row", name="B2 12.30 number")).to_be_visible(timeout=30000)
            self.return_to_documents(page, base, workbook)
            expect(page.locator("#document-file")).to_be_visible()
            self.assertEqual(page.request.get(base + "/api/auth/me").status, 200)
            files = ["/data/originals/" + item.replace("-", "") + ".original" for item in (doc, workbook)]
            digests = api.compose("exec", "-T", "api", "sha256sum", *files, capture=True).splitlines()
            self.assertEqual([line.split()[0] for line in digests],
                             [hashlib.sha256(payload).hexdigest() for payload in (media["buffer"], book)])
            result = page.request.get(base + receipt + "/result")
            self.assertEqual(result.status, 200)
            self.assertEqual(result.json()["fragments"][0]["text"], "Rendered page 1")
            self.assertEqual(result.json()["fragments"][0]["locator"], {"kind": "page", "page": 1})
            self.assertEqual(page.request.get(base + receipt + "/index-status").json()["state"], "Completed")
            stored = page.request.get(base + workbook_receipt + "/result").json()
            self.assertEqual(stored["readerVersion"], "workbook/1")
            self.assertEqual(stored["workbook"]["sheets"][0]["nonValueCells"], [{"address": "C2", "state": "blank"}])
            browser.close()


if __name__ == "__main__":
    unittest.main()
