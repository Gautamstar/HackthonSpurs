"""Verify one-click evaluation against a disposable API, PostgreSQL and the normal browser entry."""
from datetime import datetime, timedelta, timezone
from email.utils import parsedate_to_datetime
import os
import secrets
import unittest
import uuid
from unittest.mock import patch

from playwright.sync_api import expect
import test_document_ui as fixture
from workspace_client import REQUEST_HEADER, api_json, call

ROUTE = "/api/auth/judge"


class PublicJudge(fixture.WorkspaceBrowser):
    profiles = ()

    @classmethod
    def settings(cls, starts):
        """Build disposable API settings for the supplied UTC opening time."""
        return {
            "Auth__PublicJudgeAccountId": str(cls.judge_id),
            "Auth__PublicJudgeWindowStartsUtc": starts.strftime("%Y-%m-%dT%H:%M:%SZ"),
        }

    @classmethod
    def setUpClass(cls):
        """Provision a dedicated reader fixture in the test installation only."""
        cls.judge_id = uuid.uuid4()
        with patch.dict(fixture.backend.ENV, cls.settings(datetime.now(timezone.utc) - timedelta(minutes=1))):
            super().setUpClass()
        cls.owner = fixture.backend.DocumentsAPI.cookie
        status, _, user = api_json(
            fixture.backend.DocumentsAPI.base, "/api/users",
            {"username": "qa-judge", "password": secrets.token_urlsafe(32), "role": "reader", "displayName": "QA Judge"},
            cls.owner,
        )
        if status != 201:
            raise RuntimeError(f"Could not provision judge fixture: {status}")
        generated_id = uuid.UUID(user["id"])
        fixture.backend.sql(f"""UPDATE workspace_users SET "Id"='{cls.judge_id}' WHERE "Id"='{generated_id}'""")

    def restart(self, settings):
        """Reload only the disposable API under the supplied settings, preserving existing cookies in the database."""
        with patch.dict(fixture.backend.ENV, settings):
            fixture.compose("up", "-d", "--no-deps", "--force-recreate", "api")
            fixture.backend.DocumentsAPI.ready(authenticate=False)
        return fixture.backend.DocumentsAPI.base

    def enter(self, base):
        """Request a passwordless session at the given test origin and return its cookie pair and safe headers."""
        status, headers, user = api_json(base, ROUTE, method="POST")
        self.assertEqual(status, 200)
        self.assertEqual((user["role"], user["id"]), ("judge", str(self.judge_id)))
        return headers["Set-Cookie"].split(";", 1)[0], headers

    def browser_entry(self):
        """Use the normal address, with no invite fragment, to verify both entry surfaces and a real session."""
        sign_in = self.browser.new_page()
        self.addCleanup(sign_in.close)
        sign_in.goto(self.url)
        expect(sign_in.get_by_role("button", name="Judge Login", exact=True)).to_be_visible()
        expect(sign_in.get_by_role("button", name="Sign in", exact=True)).to_be_visible()

        page = self.browser.new_page(viewport={"width": 375, "height": 800})
        self.addCleanup(page.close)
        page.goto(self.url.split("#")[0])
        button = page.get_by_role("button", name="Judge Login", exact=True)
        expect(button).to_be_visible()
        bounds = button.bounding_box()
        self.assertLessEqual(bounds["x"] + bounds["width"], 375)
        if screenshot := os.environ.get("SPURS_JUDGE_SCREENSHOT"):
            page.screenshot(path=screenshot)
        button.click()
        expect(page.get_by_text("This is a shared evaluation workspace.", exact=False)).to_be_visible()
        page.goto(self.url)
        expect(page.locator("#document-file")).to_have_attribute("accept", ".xlsx,.csv,.pdf")
        page.goto(self.url.replace("#/documents", "#/users"))
        expect(page.get_by_role("form", name="Create user")).to_have_count(0)
        expect(page.get_by_role("alert")).to_have_text("Only administrators can manage users.")

    def verify_permissions(self, base, cookie):
        """Verify allowed local writes and deny administrative or billable routes for the supplied evaluation cookie."""
        self.assertEqual(api_json(base, "/api/auth/me", cookie=cookie)[2]["role"], "judge")
        self.assertEqual(api_json(base, "/api/documents", cookie=cookie)[0], 200)
        body, content_type = fixture.backend.form([
            ("file", "evaluation.xlsx", "application/octet-stream", fixture.backend.workbook()),
        ])
        headers = {**REQUEST_HEADER, "Content-Type": content_type, "Cookie": cookie}
        self.assertEqual(call(base, "/api/documents", body, {**headers, "Idempotency-Key": str(uuid.uuid4())})[0], 202)
        self.assertEqual(call(base, "/api/documents", body, {**headers, "X-OCR-Provider": "spur"})[0], 403)
        self.assertEqual(api_json(base, "/api/users", cookie=cookie)[0], 403)
        self.assertEqual(api_json(base, "/api/users", {}, cookie)[0], 403)
        self.assertEqual(api_json(base, "/api/storage/objects/test", cookie=cookie, method="DELETE")[0], 403)
        self.assertEqual(api_json(base, "/api/search", {"query": "mock"}, cookie)[0], 403)
        self.assertEqual(api_json(base, "/api/users", cookie=self.owner)[0], 200)
        for _ in range(31):
            status, _, problem = api_json(base, "/api/documents", {}, cookie)
            if status == 429:
                self.assertEqual(problem["code"], "judge_upload_rate_limited")
                break
        else:
            self.fail("Evaluation uploads did not reach their shared limit")
        owner_headers = {**headers, "Cookie": self.owner, "Idempotency-Key": str(uuid.uuid4())}
        self.assertEqual(call(base, "/api/documents", body, owner_headers)[0], 202)

    def test_open_window_and_closure(self):
        """Cover the public action, five-hour cap, absolute cutoff, replay denial, and default-off behavior."""
        base = fixture.backend.DocumentsAPI.base
        self.assertEqual(api_json(base, ROUTE, method="POST", marked=False)[0], 403)
        self.assertEqual(api_json(base, ROUTE, cookie=self.owner, method="POST")[0], 403)
        self.assertEqual(api_json(base, "/api/documents")[0], 401)
        self.browser_entry()
        cookie, headers = self.enter(base)
        flags = headers["Set-Cookie"].lower()
        for flag in ("secure", "httponly", "samesite=strict"):
            self.assertIn(flag, flags)
        self.assertIn("no-store", headers["Cache-Control"])
        within_cap = fixture.backend.sql(f"""
            SELECT MAX("ExpiresAt") BETWEEN now() + interval '4 hours 59 minutes 45 seconds'
                AND now() + interval '5 hours'
            FROM workspace_sessions WHERE "UserId"='{self.judge_id}'
        """)
        self.assertEqual(within_cap, "t")
        self.verify_permissions(base, cookie)

        cutoff = (datetime.now(timezone.utc) + timedelta(hours=1)).replace(microsecond=0)
        base = self.restart(self.settings(cutoff - timedelta(hours=24)))
        self.assertEqual(api_json(base, "/api/auth/me", cookie=cookie)[0], 401)
        late, headers = self.enter(base)
        expires = parsedate_to_datetime(headers["Set-Cookie"].split("expires=", 1)[1].split(";", 1)[0])
        self.assertEqual(expires, cutoff)
        self.assertEqual(api_json(base, "/api/auth/logout", cookie=late, method="POST")[0], 204)
        self.assertEqual(api_json(base, "/api/auth/me", cookie=late)[0], 401)

        replay, _ = self.enter(base)
        base = self.restart(self.settings(datetime.now(timezone.utc) - timedelta(days=1)))
        self.assertEqual(api_json(base, "/api/auth/me", cookie=replay)[0], 401)
        self.assertEqual(api_json(base, ROUTE, method="POST")[0], 401)
        self.assertEqual(api_json(base, ROUTE)[0], 204)
        base = self.restart({key: "" for key in self.settings(datetime.now(timezone.utc))})
        self.assertEqual(api_json(base, ROUTE, method="POST")[0], 401)
        self.assertEqual(api_json(base, ROUTE)[0], 204)
        self.assertEqual(api_json(base, "/api/auth/me", cookie=self.owner)[0], 200)


if __name__ == "__main__":
    unittest.main(verbosity=2)
