"""Exercise AC01 local versus explicit transfer with real workers, browser and offline stand-ins."""
import hashlib
import json
import os
import re
import secrets
import unittest
from uuid import UUID, uuid4

from playwright.sync_api import expect

from observation_test_environment import configure, stack
from origin_vault_fixtures import XLSX, clean_bom
from printed_fixtures import pdf
from test_document_ui import WorkspaceBrowser
from test_document_worker import wait_state
from test_semantic_index import index_state
from workspace_client import REQUEST_HEADER, api_json, call, session

PDF = "application/pdf"
OCR_MARKER = re.compile(r"^([0-9a-fA-F-]{36}) ([0-9]+)$")


def provider_activity():
    """Observe actual OCR HTTP requests and embedding body counters from the private synthetic endpoints."""
    reader_log = stack.compose("logs", "--no-log-prefix", "spur-reader", capture=True)
    pages = [(str(UUID(match[1])), int(match[2])) for line in reader_log.splitlines()
             if (match := OCR_MARKER.fullmatch(line.strip()))]
    ocr_posts = reader_log.count('"POST /internal/read ')
    vector_log = stack.compose("logs", "--no-log-prefix", "embedding-stub", capture=True)
    embedding_posts = vector_log.count('"POST /v1/embeddings ')
    stats = stack.compose("exec", "-T", "embedding-stub", "python", "-c",
                          "import urllib.request;print(urllib.request.urlopen('http://127.0.0.1:8080/requests').read().decode())",
                          capture=True)
    return pages, ocr_posts, json.loads(stats), embedding_posts


def stored(doc=None):
    """Read receipt, index job and chunk counts for the isolated DB or one validated synthetic receipt."""
    receipt = f"""WHERE "Id"='{UUID(doc)}'""" if doc else ""
    index = f"""WHERE "DocumentId"='{UUID(doc)}'""" if doc else ""
    result = stack.sql(f"""SELECT json_build_array(
        (SELECT count(*) FROM document_jobs {receipt}),
        (SELECT count(*) FROM document_index_jobs {index}),
        (SELECT count(*) FROM document_chunks {index}));""")
    return json.loads(result)


def upload(name, media, payload, *, explicit=False, cookie=None, operation=None):
    """Submit one intended mode; a provided cookie selects the administrator or reader test session."""
    body, content_type = stack.form([("file", name, media, payload)])
    headers = {**REQUEST_HEADER, "Cookie": cookie or stack.DocumentsAPI.cookie, "Content-Type": content_type,
               "Idempotency-Key": operation or str(uuid4())}
    if explicit:
        headers["X-OCR-Provider"] = "spur"
    return call(stack.DocumentsAPI.base, "/api/documents", body, headers)


class ConsentBoundary(WorkspaceBrowser):
    profiles = ("--profile", "local-pdf", "--profile", "semantic-index")

    @classmethod
    def setUpClass(cls):
        """Start real loopback services except for the deliberately fake OCR and embedding destinations."""
        configure()
        compose = [path for path in stack.ENV["COMPOSE_FILE"].split(os.pathsep)
                   if path != "tests/integration/compose.observation-test.yaml"]
        compose.extend(("compose.spur.yaml", "tests/integration/compose.ocr-test.yaml",
                        "tests/integration/compose.embedding-test.yaml"))
        stack.ENV.update(COMPOSE_FILE=os.pathsep.join(compose), UPLOAD_MAX_BYTES="262144",
                         SPUR_API_KEY="unused-test-only", SPUR_OCR_MODEL="offline-test",
                         SPUR_OCR_ENDPOINT="http://127.0.0.1:9",
                         SPUR_BASE_URL="http://embedding-stub:8080/v1", SPUR_EMBED_MODEL="test-model",
                         SPUR_EMBED_VERSION="test-v1", SPUR_EMBED_DIMENSIONS="3", SPUR_EMBEDDINGS_ENABLED="true")
        super().setUpClass()
        services = set(stack.compose("ps", "--services", "--status", "running", capture=True).split())
        assert {"api", "workbook-worker", "pdf-worker", "spur-worker", "spur-reader", "spur-index-worker",
                "embedding-stub", "postgres"} <= services

    def local(self, name, media, body, reader_version=None, failure=None):
        """Admit a synthetic local original and require actual local success or expected safe failure."""
        key = str(uuid4())
        status, _, receipt = upload(name, media, body, operation=key)
        self.assertEqual(status, 202)
        doc = receipt["id"]
        result = wait_state(doc, "Failed" if failure else "Completed", 1, seconds=60)
        if failure:
            self.assertEqual(result["failureCode"], failure)
            code, _, problem = stack.DocumentsAPI.http(f"/api/documents/{doc}/result")
            self.assertEqual((code, problem["code"]), (409, "processing_failed"))
        else:
            code, _, reading = stack.DocumentsAPI.http(f"/api/documents/{doc}/result")
            self.assertEqual((code, reading["readerVersion"]), (200, reader_version))
            self.assertTrue(reading["fragments"])
        self.assertEqual(upload(name, media, body, operation=key)[2]["id"], doc)
        self.assertEqual(index_state(doc, "NotApplicable")["attempt"], 0)
        self.assertEqual(stored(doc), [1, 0, 0])
        return doc

    def reader_cookie(self):
        """Provision one fresh local synthetic reader without reusing an external identity or secret."""
        username, password = "synthetic-" + uuid4().hex[:8], secrets.token_urlsafe(24)
        status, _, _ = api_json(stack.DocumentsAPI.base, "/api/users",
                                {"username": username, "displayName": "Synthetic reader", "role": "reader",
                                 "password": password}, stack.DocumentsAPI.cookie)
        self.assertEqual(status, 201)
        return session(stack.DocumentsAPI.base, username, password)

    def choose_in_browser(self, cleared, selected):
        """Clear one file with no request, then explicitly authorize only the named notified original."""
        page = self.workspace_page()
        uploads = []
        matcher = lambda req: req.method == "POST" and req.url.endswith("/api/documents")
        page.on("request", lambda req: uploads.append(req.headers.get("x-ocr-provider")) if matcher(req) else None)
        page.goto(self.url)
        picker = page.locator("#document-file")
        action = page.get_by_role("button", name="Upload and process", exact=True)
        before = stored()
        for name, payload in (("cleared-never-send.pdf", cleared), ("approved-original.pdf", selected)):
            picker.set_input_files({"name": name, "mimeType": PDF, "buffer": payload})
            expect(action).to_be_visible()
            expect(action).to_have_accessible_description(re.compile(rf"sent to SPUR.*only when you submit.*transcripts are indexed.*{re.escape(name)}", re.I))
            row = page.get_by_role("listitem").filter(has=page.get_by_text(name, exact=True))
            expect(row).to_contain_text("External OCR · SPUR")
            self.assertEqual(uploads, [])
            if payload == cleared:
                page.get_by_role("button", name="Clear", exact=True).click()
                expect(action).to_be_disabled()
                self.assertEqual(stored(), before)
                self.assertEqual(provider_activity(), ([], 0, {}, 0))
        with page.expect_response(lambda response: matcher(response.request)) as accepted:
            action.click()
        self.assertEqual((accepted.value.status, uploads), (202, ["spur"]))
        return accepted.value.json()["id"], accepted.value.request.headers["idempotency-key"]

    def test_no_fallback_only_the_selected_authorized_document_reaches_stubs(self):
        """Count exact OCR and embedding requests across local success/failure, reader denial, clear and opt-in."""
        self.assertEqual((stored(), provider_activity()), ([0, 0, 0], ([], 0, {}, 0)))
        local = [
            self.local("native-bom.xlsx", XLSX, clean_bom(), "workbook/1"),
            self.local("native-only.pdf", PDF, pdf(1, [["LOCAL ONLY"]]), "local-pdf/1:tesseract"),
            self.local("native-budget-fail.csv", "text/csv", b"," * 5000, failure="csv_over_budget"),
        ]
        cleared = pdf(1, [["CLEAR WITHOUT TRANSFER"]])
        selected = pdf(1, [["ADMIN OPTIONAL TRANSFER"]])
        self.assertEqual(upload("reader-attempt.pdf", PDF, selected, explicit=True, cookie=self.reader_cookie())[0], 403)
        self.assertEqual((stored(), provider_activity()), ([3, 0, 0], ([], 0, {}, 0)))
        doc, key = self.choose_in_browser(cleared, selected)
        wait_state(doc, "Completed", 1, seconds=60)
        index = index_state(doc, "Completed", seconds=30)
        self.assertEqual((index["attempt"], index["chunkCount"]), (1, 1))
        expected = ([(doc, 1)], 1, {"Rendered page 1": 1}, 1)
        self.assertEqual(provider_activity(), expected)
        self.assertEqual(upload("repeat.pdf", PDF, selected, explicit=True, operation=key)[2]["id"], doc)
        self.assertEqual((stored(), stored(doc), provider_activity()), ([4, 1, 1], [1, 1, 1], expected))
        for receipt in local:
            self.assertEqual(stored(receipt), [1, 0, 0])
        digest = hashlib.sha256(selected).hexdigest()
        cancelled = hashlib.sha256(cleared).hexdigest()
        mode = stack.sql(f"""SELECT count(*) FROM document_jobs
            WHERE "SendToOcr" AND lower("Sha256") = '{digest}' AND "Id" = '{UUID(doc)}';""")
        self.assertEqual(mode, "1")
        self.assertEqual(stack.sql(f"""SELECT count(*) FROM document_jobs WHERE lower("Sha256") = '{cancelled}';"""), "0")


if __name__ == "__main__":
    unittest.main(verbosity=2)
