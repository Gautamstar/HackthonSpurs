"""Drive the shipped private proof controls against a real, explicitly switched synthetic workspace."""
import os
import re
from pathlib import Path
from tempfile import TemporaryDirectory
from urllib.parse import parse_qs, urlencode, urlsplit
from uuid import UUID, uuid4

from playwright.sync_api import expect

from explicit_scoped_proof_cases import approved, case_path, operand
from explicit_scoped_proof_stack import switch
from observation_test_environment import configure, stack, terminal_run, wait_for
from origin_vault_baseline import admit
from origin_vault_coverage_probe import DECLARATION, IDENTITY, value
from origin_vault_directory_cases import CERTIFICATE_SHEET, R1, reader_account, request
from origin_vault_fixtures import DECLARATION as HEADERS, XLSX, book, clean_bom
from test_document_ui import WorkspaceBrowser


class ScopedProofBrowser(WorkspaceBrowser):
    """Separate finding an observed row, reviewing assertions, linking exact versions and choosing reliance."""

    profiles = ()

    @classmethod
    def setUpClass(cls):
        """Enable proof commands only in this randomly named local fixture after rehearsing the real operator switch."""
        configure()
        assert stack.PROJECT.startswith("spurs-test-") and stack.ENV["COMPOSE_DISABLE_ENV_FILE"] == "1"
        folder = TemporaryDirectory(prefix="fixture-proof-ui-")
        cls.addClassCleanup(folder.cleanup)
        override = Path(folder.name) / "enable.yaml"
        override.write_text('services:\n  api:\n    environment:\n      ProductProof__ScopedWritesEnabled: "true"\n',
                            encoding="utf-8")
        stack.ENV["COMPOSE_FILE"] += os.pathsep + str(override)
        super().setUpClass()
        switch()
        cls.admin = stack.DocumentsAPI.cookie
        _, cls.reader = reader_account(cls.admin)
        bom = str(UUID(admit("synthetic-case-input.xlsx", XLSX, clean_bom(), cls.reader)))
        printed = (R1, "R1", 10, "SYN-FLANGE", "Mexico", "Supplier Declaration", "2026-01-01",
                   "2099-12-31", "Fictive Metals", "SYN-MET-1", "L-A", "Mexico")
        source_book = book(((CERTIFICATE_SHEET, ((*HEADERS, "Manufacturing Origin"), printed)),))
        source = str(UUID(admit("synthetic-case-source.xlsx", XLSX, source_book, cls.reader)))
        wait_for(lambda: terminal_run(bom) and terminal_run(source))
        cls.material = operand(cls.reader, bom, R1, 4)
        cls.declaration = operand(cls.reader, source, CERTIFICATE_SHEET, 2)

    def open_pair(self, page):
        """Open the declaration then its real proposed or recorded counterpart, refusing a similarly named sibling."""
        receipt, version, key = self.declaration
        page.goto(self.url + "/" + receipt + "/fiche?" + urlencode(dict(rowKey=key, projectionVersion=version)))
        choices = page.get_by_role("link", name="Compare this source for the input", exact=True)
        expect(choices.first).to_be_visible()
        for choice in choices.all():
            route = urlsplit(choice.get_attribute("href").lstrip("#"))
            if (self.material[0] in route.path and parse_qs(route.query).get("rowKey") == [self.material[2]]):
                choice.click()
                expect(page.get_by_role("heading", name="Evidence decisions for this input")).to_be_visible()
                expect(page.get_by_role("heading", name="Selected documentary source")).to_be_visible()
                return
        self.fail("No visible proof link addressed the expected material and exact declaration.")

    def coverage(self, expected):
        """Verify independently annotated comparable total, documentary share and unknown complement in the real tracker."""
        metrics = value(request, self.reader, self.material[0], R1, "R1")
        self.assertEqual((metrics["totalValue"], metrics["currency"], metrics["evidenceCoveragePercent"]),
                         (1000, "CAD", expected))
        self.assertEqual(metrics["unknownOriginValue"], 1000 if expected == 0 else 310.2)

    def commit_action(self, page, action, button, count=0, rely_on_source=False):
        """Choose the named intent and explicit pins on the rendered form, then inspect the actual HTTP mutation."""
        form = page.get_by_role("form", name="Record a decision")
        form.get_by_role("combobox", name="What do you want to record?").select_option(action)
        submit = form.get_by_role("button", name=button, exact=True)
        expect(submit).to_be_disabled()
        if action == "rely":
            form.get_by_role("combobox", name="Field", exact=True).select_option("declaredOrigin")
            choice = form.get_by_role("combobox", name="Decision", exact=True)
            if rely_on_source:
                option = choice.get_by_role("option", name=re.compile(r"^Source 1"))
                choice.select_option(label=option.text_content())
            else:
                choice.select_option("unresolved")
        else:
            pins = form.get_by_role("group", name="Choose the exact reviewed assertions").get_by_role("checkbox")
            expect(pins).to_have_count(count)
            for checkbox in pins.all():
                expect(checkbox).not_to_be_checked()
                checkbox.check()
        form.get_by_role("textbox", name="Reason for this decision").fill("Invented, inspected " + action)
        with page.expect_response(lambda res: "/proof-case?" in res.url and res.request.method == "POST") as observed:
            submit.press("Enter")
        res = observed.value
        self.assertEqual((res.status, res.request.post_data_json["action"]), (200, action))
        if action != "rely":
            self.assertEqual(len(res.request.post_data_json["assertions"]), count)
        expect(page.get_by_role("status").filter(has_text="Recorded: " + button)).to_be_visible()

    def test_material_and_declaration_keep_review_link_and_reliance_separate(self):
        """Check zero before/after reviews, 68.98 only after linking, and no silent renewal or reader controls."""
        page = self.workspace_page()
        self.open_pair(page)
        self.coverage(0)
        approved(self.admin, self.reader, self.material, R1, 4, IDENTITY)
        source_pins = approved(self.admin, self.reader, self.declaration, CERTIFICATE_SHEET, 2, DECLARATION)
        self.coverage(0)
        page.reload()
        self.commit_action(page, "establish", "Establish input baseline", len(IDENTITY))
        self.coverage(0)
        self.commit_action(page, "link", "Link this reviewed source", len(DECLARATION))
        self.coverage(68.98)

        path = case_path(self.material, self.declaration)
        view = request(self.reader, path)
        claim, = [c for c in view["source"]["assertions"] if c["field"] == "declaredOrigin"]
        self.assertIn({"assertionId": claim["assertionId"], "version": 1}, source_pins)
        decision = f'/api/documents/{self.declaration[0]}/reviews/{claim["assertionId"]}/decisions'
        for expected, action in [(1, "unresolved"), (2, "accept")]:
            request(self.admin, decision, dict(operationId=str(uuid4()), expectedVersion=expected,
                                               action=action, reason="Invented changed source position"))
            self.coverage(0)
        page.reload()
        self.commit_action(page, "renew", "Renew authorization for this source", len(DECLARATION))
        self.coverage(68.98)
        self.commit_action(page, "rely", "Record reliance decision", rely_on_source=True)
        self.coverage(68.98)
        other, = [c for c in view["source"]["assertions"] if c["field"] == "manufacturingOrigin"]
        self.assertEqual((other["version"], other["assertion"]["evidence"][0]["locator"]["range"]), (0, "L2"))
        review = f'/api/documents/{self.declaration[0]}/reviews/{other["assertionId"]}/decisions'
        request(self.admin, review, dict(operationId=str(uuid4()), expectedVersion=0, action="correct",
                                         correctedValue="CN", reason="Invented competing correction on physical L2"))
        self.coverage(0)
        page.reload()
        expected = [("E2", "E1", "Declared origin", "MX", 3, claim["assertionId"]),
                    ("L2", "L1", "Manufacturing origin", "CN", 1, other["assertionId"])]
        self.inspect_conflict(page, expected)
        self.commit_action(page, "rely", "Record reliance decision")
        self.coverage(0)
        page.get_by_text("Recent decisions for this input", exact=True).click()
        expect(page.get_by_text("Invented, inspected renew", exact=True)).to_be_visible()
        self.assertEqual(len(request(self.reader, path)["events"]), 5)

        context = self.browser.new_context(locale="en-US")
        self.addCleanup(context.close)
        name, token = self.reader.split("=", 1)
        context.add_cookies([dict(name=name, value=token, url=self.url.split("#")[0], httpOnly=True)])
        read_only = context.new_page()
        self.open_pair(read_only)
        expect(read_only.get_by_text("You can inspect this case.", exact=False)).to_be_visible()
        expect(read_only.get_by_role("form", name="Record a decision")).to_have_count(0)
        self.inspect_conflict(read_only, expected)
        self.assertEqual(len(request(self.reader, path)["events"]), 5)

    def inspect_conflict(self, page, expected):
        """Follow both disputed value citations, distinguish headers and verify each review's exact live version."""
        case_url = page.url
        warning = page.get_by_role("region", name="Conflicting reviewed origins")
        expect(warning).to_contain_text("cannot support documentary coverage")
        expect(warning.get_by_role("listitem")).to_have_count(len(expected))
        for cell, header, field, country, version, assertion in expected:
            link = page.get_by_role("link", name=re.compile(cell + "$"))
            item = warning.get_by_role("listitem").filter(has=link)
            expect(item).to_contain_text("Current reviewed value: " + country)
            expect(item).to_contain_text("Supporting citations: " + CERTIFICATE_SHEET + " · " + header)
            item.get_by_role("link").press("Enter")
            expect(page).to_have_url(re.compile("/assertion/" + re.escape(assertion) + "$"))
            detail = page.get_by_role("region", name=field, exact=True)
            expect(detail).to_contain_text(f"Version {version}")
            expect(detail.locator("[data-reviewed-value]")).to_have_text(country)
            original = page.get_by_role("region", name=field + " · Original source")
            expect(original.get_by_role("link", name=re.compile(cell + "$"))).to_be_visible()
            page.go_back()
            expect(page).to_have_url(case_url)
            expect(warning).to_be_visible()


if __name__ == "__main__":
    import unittest
    unittest.main(verbosity=2)
