"""Validate public entry and exact private-route continuation with invented browser traffic."""
import os
import unittest
from urllib.parse import urlencode, urlsplit

from playwright.sync_api import expect, sync_playwright

from proof_case_browser_stub import ACTOR, BASE, DIST, MATERIAL
from test_merged_workspace_ui import MergedWorkspaceFixture, QUOTE, TECHNICAL


WORKSPACE = BASE + "/#/workspace"
ROOT = BASE + "/"
SAMPLE = BASE + "/#/p/EX-100?share=0&lots=0"
ME = ("GET", "/api/auth/me")
LOGIN = ("POST", "/api/auth/login")
DEEP = BASE + f"/#/documents/{MATERIAL}/page/2?" + urlencode(dict(quote=QUOTE))
FIXTURE_ACCOUNT = dict(id=ACTOR, username="invented", displayName="Synthetic listener", role="reader", active=True)


class GuestIntroductionFixture(MergedWorkspaceFixture):
    """Track guest requests before simulating one explicit successful sign-in."""

    def __init__(self):
        """Start with the account signed out and keep all guest requests separate."""
        super().__init__("reader")
        self.guest_requests = []
        self.private_reads = []
        self.outside = []
        self.authenticated = False

    def respond(self, route):
        """Intercept all traffic; allow only locally mocked session negotiation until login."""
        request = route.request
        url = urlsplit(request.url)
        if url.netloc != urlsplit(BASE).netloc:
            self.outside.append((request.method, url.netloc, url.path))
            return route.abort()
        if self.authenticated or not url.path.startswith("/api/"):
            if self.authenticated and request.method == "GET" and url.path.startswith("/api/"):
                self.private_reads.append(url.path)
            return super().respond(route)
        key = request.method, url.path
        self.guest_requests.append(key)
        if key == LOGIN and request.post_data_json == dict(username="invented", password="fixture-only-passphrase"):
            self.authenticated = True
            return route.fulfill(json=FIXTURE_ACCOUNT)
        return route.fulfill(status=401, json=dict(code="unauthorized", status=401))


class GuestIntroductionBrowser(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Run real Chrome against the integration's production bundle."""
        assert (DIST / "index.html").is_file(), "Build the integration branch first."
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def open(self, url, *, mobile=False, authenticated=False):
        """Visit an exact hash with all traffic intercepted in a fresh guest context."""
        fixture = GuestIntroductionFixture()
        fixture.authenticated = authenticated
        viewport = dict(width=390, height=844) if mobile else dict(width=1440, height=1000)
        context = self.browser.new_context(locale="en-US", viewport=viewport,
                                           has_touch=mobile, reduced_motion="reduce", service_workers="block")
        self.addCleanup(context.close)
        context.route("**/*", fixture.respond)
        page = context.new_page()
        page.goto(url)
        return page, fixture

    def test_public_root_entry_keeps_sign_in_open_after_explicit_start(self):
        """Both fresh root URLs show the intro before login; sign-in never changes the URL."""
        for url in (ROOT, ROOT + "#/"):
            with self.subTest(url=url):
                page, fixture = self.open(url, mobile=True)
                intro = page.locator(".landing")
                form = page.get_by_role("form", name="Sign in")
                expect(intro.get_by_role("heading", level=1)).to_be_focused()
                expect(form).to_have_count(0)
                intro.get_by_role("button", name="Sign in to the workspace", exact=True).first.tap()
                expect(form).to_be_visible()
                expect(page.get_by_role("heading", name="Sign in", level=1)).to_be_focused()
                form.get_by_label("Username").fill("invented")
                form.get_by_role("button", name="Sign in", exact=True).press("Enter")
                expect(form).to_be_visible()
                expect(intro).to_have_count(0)
                expect(page).to_have_url(url)
                self.assertEqual(set(fixture.guest_requests), {ME})
                self.assertEqual(fixture.outside, [])

    def test_verified_root_opens_dashboard_but_expiry_prompts_sign_in(self):
        """A verified session skips the intro; expiry at root never sends a user back there."""
        page, fixture = self.open(ROOT, authenticated=True)
        expect(page.get_by_role("heading", name="Dashboard", level=1)).to_be_visible()
        expect(page.locator(".landing")).to_have_count(0)
        fixture.authenticated = False
        page.evaluate("window.dispatchEvent(new Event('workspace:unauthorized'))")
        expect(page.get_by_role("form", name="Sign in")).to_be_visible()
        expect(page.get_by_role("status")).to_contain_text("Your session ended")
        expect(page.locator(".landing")).to_have_count(0)
        expect(page).to_have_url(ROOT)
        self.assertEqual(fixture.outside, [])

    def test_public_sample_passport_remains_independent_of_workspace_entry(self):
        """The synthetic buyer passport neither shows auth views nor asks for a private session."""
        page, fixture = self.open(SAMPLE)
        expect(page.get_by_role("heading", name="Example welded bracket", exact=True)).to_be_visible()
        expect(page.get_by_role("form", name="Sign in")).to_have_count(0)
        expect(page.locator(".landing")).to_have_count(0)
        self.assertEqual(fixture.guest_requests, [])
        self.assertEqual(fixture.outside, [])

    def test_login_first_optional_intro_returns_to_same_address_without_reading_private_data(self):
        """Open the intro voluntarily from sign-in, then return without a login or data request."""
        page, fixture = self.open(WORKSPACE, mobile=True)
        form = page.get_by_role("form", name="Sign in")
        expect(form).to_be_visible()
        expect(page.locator(".landing")).to_have_count(0)
        page.get_by_role("button", name="About Origin Vault").press("Enter")
        intro = page.locator(".landing")
        expect(intro.get_by_role("heading", level=1)).to_be_focused()
        expect(intro.get_by_role("figure")).to_be_visible()
        expect(form).to_have_count(0)
        expect(page).to_have_url(WORKSPACE)
        self.assertTrue(page.evaluate("() => document.documentElement.scrollWidth === innerWidth"))
        intro.locator(".landing__bar").get_by_role("button", name="Sign in", exact=True).tap()
        expect(form).to_be_visible()
        expect(page.get_by_role("heading", name="Sign in", level=1)).to_be_focused()
        expect(page).to_have_url(WORKSPACE)
        self.assertEqual(set(fixture.guest_requests), {ME})
        self.assertEqual(fixture.outside, [])

    def test_protected_deep_link_stays_private_and_resumes_exact_page_after_sign_in(self):
        """Never replace the deep link with intro or request its reading before the account verifies."""
        page, fixture = self.open(DEEP)
        form = page.get_by_role("form", name="Sign in")
        expect(form).to_be_visible()
        expect(page.get_by_role("button", name="About Origin Vault")).to_have_count(0)
        expect(page.locator("#reading-page-2")).to_have_count(0)
        expect(page).to_have_url(DEEP)
        self.assertEqual(set(fixture.guest_requests), {ME})
        form.get_by_label("Username").fill("invented")
        form.get_by_label("Password").fill("fixture-only-passphrase")
        form.get_by_role("button", name="Sign in", exact=True).press("Enter")
        expect(page).to_have_url(DEEP)
        expect(page.locator("#reading-page-2 mark")).to_have_text(QUOTE)
        expect(page.locator("#reading-page-1 mark")).to_have_count(0)
        self.assertEqual(fixture.guest_requests.count(LOGIN), 1)
        self.assertIn(TECHNICAL + "/result", fixture.private_reads)
        self.assertEqual(fixture.outside, [])
