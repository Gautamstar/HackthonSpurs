"""Exercise the language selector against the real disposable API, PostgreSQL and browser."""
import concurrent.futures
import json
import secrets
import unittest
import uuid

from playwright.sync_api import expect
import test_document_api as backend
import test_document_ui as fixture
from workspace_client import ADMIN, PASSWORD, api_json, call


def choose(page, language):
    """Choose language in the current account panel and verify the live document language."""
    selector = page.locator(".user-card select")
    selector.select_option(language)
    expect(selector).to_have_value(language)
    expect(page.locator("html")).to_have_attribute("lang", language)


def login(page, name, password):
    """Sign in through the visible form on page using the given disposable identity."""
    form = page.locator("form").filter(has=page.locator("input[name=username]"))
    form.locator("[name=username]").fill(name)
    form.locator("[name=password]").fill(password)
    form.locator("[type=submit]").click()
    expect(page.locator(".user-card select")).to_be_visible()


def switch_account(page, name, password):
    """Sign out via the panel and authenticate name on the same browser profile."""
    page.locator(".user-card__signout").click()
    login(page, name, password)


class WorkspaceLanguage(fixture.WorkspaceBrowser):
    profiles = ()

    def test_live_form_and_late_problem(self):
        """Preserve an unsent file and re-render an existing or late error without replaying it."""
        page = self.workspace_page()
        sent = []
        page.on("request", lambda req: sent.append(req) if req.method == "POST" and req.url.endswith("/api/documents") else None)
        page.goto(self.url)
        file_input = page.locator("#document-file")
        file_input.set_input_files({"name": "language.csv", "mimeType": "text/csv", "buffer": backend.CSV})
        expected = {}
        titles = {}
        error = page.locator("form [role=alert]")
        submit = page.locator("button[value=ocr]")
        for index, lang in enumerate(("en", "es", "fr")):
            choose(page, lang)
            self.assertEqual(file_input.evaluate("(el) => el.files[0].name"), "language.csv")
            if index:
                expect(error).not_to_have_text(previous)
            with page.expect_response(lambda r: r.url.endswith("/api/documents") and r.request.method == "POST") as event:
                submit.click()
            result = event.value
            self.assertEqual(result.request.header_value("accept-language"), lang)
            self.assertEqual(result.header_value("content-language"), lang)
            self.assertEqual((result.status, result.json()["code"]), (503, "ocr_disabled"))
            titles[lang] = result.json()["title"]
            expect(error).to_be_visible()
            previous = expected[lang] = error.inner_text()
            self.assertEqual(len(sent), index + 1)
        self.assertEqual(len(set(titles.values())), 3)
        self.assertEqual(len(set(expected.values())), 3)

        # Delay only delivery; the response itself is produced by the real API in French.
        held = []
        page.route("**/api/documents", lambda route: held.append((route, route.fetch())))
        submit.click()
        expect(submit).to_be_disabled()
        for _ in range(50):
            if held:
                break
            page.wait_for_timeout(50)
        self.assertEqual(len(held), 1)
        route, response = held[0]
        self.assertEqual(response.headers["content-language"], "fr")
        choose(page, "es")
        route.fulfill(response=response)
        expect(error).to_have_text(expected["es"])
        self.assertEqual(len(sent), 4)
        self.assertEqual(file_input.evaluate("(el) => el.files[0].name"), "language.csv")
        page.reload()
        expect(page.locator(".user-card select")).to_have_value("es")

    def test_preference_is_scoped_to_identity(self):
        """Switch between two real accounts on one browser without inheriting the other's choice."""
        base = backend.DocumentsAPI.base
        name, password = "locale-" + uuid.uuid4().hex[:10], secrets.token_urlsafe(24)
        status, _, _ = api_json(base, "/api/users", {"username": name, "displayName": "Language fixture",
                                "role": "reader", "password": password}, backend.DocumentsAPI.cookie)
        self.assertEqual(status, 201)
        page = self.browser.new_page(locale="en-US")
        self.addCleanup(page.close)
        page.goto(self.url)
        login(page, ADMIN, PASSWORD)
        choose(page, "fr")
        switch_account(page, name, password)
        expect(page.locator(".user-card select")).to_have_value("en")
        choose(page, "es")
        switch_account(page, ADMIN, PASSWORD)
        expect(page.locator(".user-card select")).to_have_value("fr")
        switch_account(page, name, password)
        expect(page.locator(".user-card select")).to_have_value("es")

        # Keep a second, independently authenticated browser session active in French.
        admin_page = self.workspace_page()
        admin_page.goto(self.url)
        choose(admin_page, "fr")
        missing = str(uuid.uuid4())
        for active, locale in ((page, "es"), (admin_page, "fr"), (page, "es")):
            with active.expect_response(lambda r: r.url.endswith("/api/documents/" + missing)) as response:
                active.goto(self.url + "/" + missing)
            self.assertEqual(response.value.status, 404)
            self.assertEqual(response.value.request.header_value("accept-language"), locale)
            self.assertEqual(response.value.header_value("content-language"), locale)
            active.goto(self.url)

    def test_primary_workspace_routes_render_in_every_language(self):
        """Render the private workspace routes and their main content without exceptions or untranslated screen shells."""
        page = self.workspace_page()
        errors = []
        page.on("pageerror", lambda error: errors.append(type(error).__name__))
        page.goto(self.url)
        for route in ("products", "review", "problems", "documents", "search", "passports", "access", "users", "settings"):
            page.goto(self.url.replace("#/documents", "#/" + route))
            active = page.locator(f'.sidebar a[href="#/{route}"]')
            expect(active).to_have_attribute("aria-current", "page")
            views = []
            for lang in ("en", "es", "fr"):
                choose(page, lang)
                main = page.locator("main")
                expect(main.locator("h1").first).to_be_visible()
                # Use headings/buttons only: changes in timestamps or loading counts cannot satisfy this check.
                views.append(tuple(main.locator("h1,h2,button").all_inner_texts()))
            with self.subTest(route=route):
                self.assertEqual(len(set(views)), 3, "The visible controls should follow the selector")
        self.assertEqual(errors, [])

    def test_server_negotiation_is_request_scoped(self):
        """Negotiate parallel anonymous errors as independent requests with one stable public contract."""
        base = backend.DocumentsAPI.base
        cases = [(None, "en"), ("de-DE", "en"), ("en", "en"), ("es-CL", "es"), ("fr-CA", "fr")]
        def problem(case):
            """Obtain the real HTTP problem and verify its headers for the offered and expected language pair."""
            offered, expected = case
            status, headers, payload = call(base, "/api/auth/me", headers={"Accept-Language": offered} if offered else {})
            self.assertEqual((status, payload["status"], payload["code"]), (401, 401, "authentication_required"))
            self.assertEqual(headers["Content-Language"], expected)
            self.assertIn("accept-language", headers["Vary"].lower())
            return payload["title"]
        with concurrent.futures.ThreadPoolExecutor(max_workers=5) as pool:
            titles = list(pool.map(problem, cases))
        self.assertEqual(titles[:3], [titles[0]] * 3)
        self.assertEqual(len(set(titles)), 3)

    def test_historical_reading_is_not_reprocessed(self):
        """Change locale on a synthetic persisted OCR result without mutating or translating its evidence."""
        receipt = backend.DocumentsAPI().upload()[2]
        doc_id = str(uuid.UUID(receipt["id"]))
        result = dict(backend.RESULT_EXAMPLES["unreadableSection"]["value"], documentId=doc_id)
        backend.sql(f"""UPDATE document_jobs SET "State"='Completed', "Attempt"=1,
                    "ResultJson"=$fixture${json.dumps(result)}$fixture$ WHERE "Id"='{doc_id}';""")
        page = self.workspace_page()
        writes = []
        page.on("request", lambda r: writes.append(r.method) if "/api/" in r.url and r.method != "GET" else None)
        page.goto(self.url + "/" + doc_id)
        notices = []
        for lang in ("en", "es", "fr"):
            choose(page, lang)
            fragment = result["fragments"][0]
            expect(page.get_by_text(fragment["text"], exact=False)).to_be_visible()
            warning = page.locator("section.panel li").last
            catalog = backend.ROOT / "backend/Shared/HackthonSpurs.Resources/locales" / (lang + ".json")
            expect(warning).to_contain_text(json.loads(catalog.read_text(encoding="utf8"))["messages"][result["warnings"][0]["code"]])
            notices.append(warning.evaluate("(el) => { const copy = el.cloneNode(true); copy.querySelector('strong')?.remove(); return copy.textContent.trim(); }"))
        self.assertEqual(len(set(notices)), 3)
        self.assertEqual(writes, [])
        stored = backend.sql(f"""SELECT "ResultJson"::text FROM document_jobs WHERE "Id"='{doc_id}';""")
        self.assertEqual(json.loads(stored), result)


if __name__ == "__main__":
    unittest.main(verbosity=2)
