"""Exercise proof-case route and mutation safety against a real compiled UI and synthetic API."""
import os
import re
import unittest
from urllib.parse import parse_qs, urlsplit

from playwright.sync_api import expect, sync_playwright

from proof_case_browser_stub import CaseBrowserStub, DIST, FIRST, KEYS, LINKS, MATERIAL, SECOND, assertion_refs, fiche, operand
from recorded_origin_ui_cases import RecordedOriginCases


def case_address(source=None):
    """Address the exact material and optional declaration exposed by the fixture."""
    operands = {"sourceDocumentId": source, "sourceProjectionVersion": 1, "sourceRowKey": KEYS[source]} if source else {}
    return fiche(MATERIAL, case="proof", **operands)


def verify_pair(address, source, from_declaration=False):
    """Check that both directional links carry the same exact material and declaration operands."""
    path, query = urlsplit(address).fragment.split("?")
    assert path == f"/documents/{MATERIAL}/fiche", path
    context = {"from": ["declaration"]} if from_declaration else {}
    assert parse_qs(query) == dict(**context, case=["proof"], rowKey=[KEYS[MATERIAL]], projectionVersion=["1"],
                                  sourceDocumentId=[source], sourceProjectionVersion=["1"], sourceRowKey=[KEYS[source]])


def choose_action(page, name):
    """Choose only the exact action presented in the case form, never one supplied by a route."""
    form = page.get_by_role("form", name="Record a decision", exact=True)
    form.get_by_role("combobox", name="What do you want to record?", exact=True).select_option(name)
    return form


class ProofCaseUi(RecordedOriginCases, unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Launch a clean installed browser and refuse to substitute a development build."""
        assert (DIST / "index.html").is_file(), "Run npm --prefix frontend run build before this test."
        driver = sync_playwright().start()
        cls.addClassCleanup(driver.stop)
        cls.browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        cls.addClassCleanup(cls.browser.close)

    def page(self, role, target, stub_factory=CaseBrowserStub):
        """Open target with a new context and the requested role on the chosen synthetic stub."""
        context = self.browser.new_context(locale="en-US", viewport={"width": 1280, "height": 800}, service_workers="block")
        self.addCleanup(context.close)
        stub = stub_factory(role)
        context.route("**/*", stub.respond)
        page = context.new_page()
        page.goto(target)
        return page, stub

    def test_deliberate_reader_case_and_directional_pairs(self):
        """Only explicit valid routes read cases; a reader never sees mutation controls."""
        page, backend = self.page("reader", fiche(MATERIAL))
        expect(page.get_by_role("heading", level=1, name="Invented spacer")).to_be_focused()
        expect(page.get_by_role("link", name="Inspect evidence decisions")).to_be_visible()
        pairs = page.get_by_role("link", name="Compare this source for the input", exact=True)
        expect(pairs).to_have_count(2)
        for link, source in zip(pairs.all(), (FIRST, SECOND), strict=True):
            verify_pair("http://localhost/" + link.get_attribute("href"), source)
        self.assertEqual(backend.gets, [])
        page.goto(fiche(FIRST))
        expect(pairs).to_have_count(1)
        verify_pair("http://localhost/" + pairs.first.get_attribute("href"), FIRST, from_declaration=True)
        page.goto(fiche(SECOND))
        expect(pairs).to_have_count(1)
        verify_pair("http://localhost/" + pairs.first.get_attribute("href"), SECOND, from_declaration=True)
        self.assertEqual(backend.gets, [])
        pairs.first.press("Enter")
        expect(page.get_by_role("heading", name="Evidence decisions for this input")).to_be_focused()
        expect(page.get_by_text("Only an administrator can record decisions.", exact=False)).to_be_visible()
        expect(page.get_by_role("form", name="Record a decision")).to_have_count(0)
        expect(page.get_by_role("button", name=re.compile(r"^Review:"))).to_have_count(0)
        self.assertEqual(backend.gets, [dict(rowKey=[KEYS[MATERIAL]], projectionVersion=["1"], sourceDocumentId=[SECOND],
                                             sourceRowKey=[KEYS[SECOND]], sourceProjectionVersion=["1"])])
        page.get_by_role("link", name="Return to the cited row").click()
        expect(page).to_have_url(fiche(SECOND))
        expect(pairs.first).to_be_focused()
        for invalid in [case_address() + "&from=declaration", fiche(MATERIAL, case="proof", sourceDocumentId=SECOND), fiche(SECOND, case="proof"),
                        case_address(SECOND) + "&case=proof", case_address(SECOND) + "&sourceProjectionVersion=2"]:
            page.goto(invalid)
            expect(page.get_by_role("alert")).to_contain_text("does not identify an exact material")
        self.assertEqual((len(backend.gets), backend.posts), (1, []))

    def test_exact_link_selection_lost_ack_and_stale_comparison(self):
        """Require intent and reason; retry unchanged and block a stale CAS until an explicit reload."""
        page, backend = self.page("admin", case_address(SECOND))
        form = choose_action(page, "link")
        checks = form.get_by_role("checkbox")
        expect(checks).to_have_count(len(assertion_refs(SECOND)))
        action = form.get_by_role("button", name="Link this reviewed source", exact=True)
        expect(action).to_be_disabled()
        first_digest = backend.digest
        for checkbox in checks.all():
            expect(checkbox).not_to_be_checked()
            checkbox.check()
        expect(action).to_be_disabled()
        form.get_by_role("textbox", name="Reason for this decision").fill("Compared the cited invented declaration.")
        expect(action).to_be_enabled()
        self.assertEqual(backend.posts, [])
        backend.lose_next_ack = True
        action.click()
        retry = page.get_by_role("button", name="Retry the same decision", exact=True)
        expect(retry).to_be_visible()
        expect(action).to_be_disabled()
        retry.click()
        expect(page.get_by_role("status").filter(has_text="Recorded: Link this reviewed source")).to_be_visible()
        self.assertEqual(len(backend.journal), 1)
        self.assertEqual(backend.posts[0], backend.posts[1])
        query, payload = backend.posts[0]
        self.assertEqual(query["sourceDocumentId"], [SECOND])
        self.assertEqual(payload["assertions"], assertion_refs(SECOND))
        self.assertEqual(payload["expectedDigest"], first_digest)
        self.assertEqual(payload["reason"], "Compared the cited invented declaration.")

        page.goto(case_address())
        form = choose_action(page, "rely")
        form.get_by_role("combobox", name="Field", exact=True).select_option("declaredOrigin")
        option = form.get_by_role("combobox", name="Decision", exact=True)
        labels = option.get_by_role("option", name=re.compile(r"Rely on MX")).all_text_contents()
        self.assertEqual(len(set(labels)), 2)
        self.assertIn("2026-06-01", labels[0])
        self.assertIn("June statement checked", labels[0])
        self.assertIn("2026-09-01", labels[1])
        self.assertIn("September statement checked", labels[1])
        self.assertTrue(all(doc[-8:] not in label for doc, label in zip((FIRST, SECOND), labels, strict=True)))
        chosen = operand(SECOND)["assertions"][-1]["assertionId"]
        option.select_option(LINKS[SECOND] + "/" + chosen)
        selected_detail = form.get_by_role("link", name="Inspect the selected review", exact=True).locator("..")
        expect(selected_detail).to_contain_text("As printed: Mexico")
        expect(selected_detail).to_contain_text("Current reviewed value: MX")
        form.get_by_role("textbox", name="Reason for this decision").fill("Use the second exact source.")
        before_conflict = backend.digest
        read_total = len(backend.gets)
        backend.generation += 1
        stale = form.get_by_role("button", name="Record reliance decision", exact=True)
        stale.click()
        reload_case = page.get_by_role("button", name="Reload the case and inspect the changes", exact=True)
        expect(reload_case).to_be_visible()
        expect(stale).to_be_disabled()
        self.assertEqual(len(backend.posts), 3)
        self.assertEqual(len(backend.gets), read_total)
        rejected = backend.posts[-1][1]
        self.assertEqual((rejected["expectedDigest"], rejected["expectedVersion"], rejected["linkId"], rejected["assertionId"]),
                         (before_conflict, 0, LINKS[SECOND], chosen))
        reload_case.click()
        expect(form.get_by_role("combobox", name="What do you want to record?", exact=True)).to_have_value("")
        self.assertEqual(len(backend.posts), 3)
        self.assertEqual(len(backend.gets), read_total + 1)

    def test_review_updates_case_without_submitting_proof(self):
        """A deliberate review uses its own API and reloads the proof versions without a proof write."""
        page, backend = self.page("admin", case_address())
        page.get_by_text(re.compile(r"^Inspect cited assertions")).click()
        review = page.get_by_role("button", name=re.compile(r"^Review: Part"), exact=False)
        review.click()
        accept = page.get_by_role("button", name="Accept", exact=True)
        expect(accept).to_be_visible()
        self.assertEqual(backend.review_posts, [])
        accept.click()
        expect(page.get_by_role("heading", name="Evidence decisions for this input")).to_be_visible()
        expect(page.get_by_role("form", name="Record a decision")).to_be_visible()
        self.assertEqual((len(backend.review_posts), len(backend.gets), backend.posts), (1, 2, []))
        expect(review).to_be_focused()
        expect(page.get_by_text(re.compile(r"Review: .* · v2")).first).to_be_visible()

    def test_returned_counterpart_must_match_requested_row(self):
        """A malformed view for a different counterpart offers no administrator decisions."""
        page, backend = self.page("admin", fiche(MATERIAL))
        expect(page.get_by_role("link", name="Inspect evidence decisions")).to_be_visible()
        backend.wrong_source = True
        page.goto(case_address(SECOND))
        expect(page.get_by_role("alert")).to_contain_text("does not identify an exact material")
        expect(page.get_by_role("form", name="Record a decision")).to_have_count(0)
        self.assertEqual((len(backend.gets), backend.posts), (1, []))

    def test_equal_business_details_prompt_inspection_of_both_exact_reviews(self):
        """Never disambiguate genuinely identical printed details by choosing a source automatically."""
        page, backend = self.page("admin", fiche(MATERIAL))
        expect(page.get_by_role("heading", name="Invented spacer")).to_be_visible()
        backend.identical_details = True
        page.get_by_role("link", name="Inspect evidence decisions").click()
        form = choose_action(page, "rely")
        form.get_by_role("combobox", name="Field", exact=True).select_option("declaredOrigin")
        expect(form.get_by_text("inspect both cited reviews", exact=False)).to_be_visible()
        expect(form.get_by_role("combobox", name="Decision", exact=True)).to_have_value("")
        form.get_by_text("Compare the cited sources", exact=True).click()
        for index, document in enumerate((FIRST, SECOND), start=1):
            link = form.get_by_role("link", name=f"Inspect source {index}")
            expect(link).to_have_attribute("href", f"#/review/{document}/assertion/{operand(document)['assertions'][-1]['assertionId']}")
        self.assertEqual(backend.posts, [])


if __name__ == "__main__":
    unittest.main()
