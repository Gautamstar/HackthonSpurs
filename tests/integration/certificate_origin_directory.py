"""Exercise printed-origin discovery in real same-part declarations without route or cell hints."""
import re

from playwright.sync_api import expect

from origin_vault_fixtures import DECLARATION, book

PART = "SYN-SAME-CERT-PART"
SHEET = "Declared scopes"


def identical_scope_certificates():
    """Create three otherwise identical source rows; one with no printed country must stay unidentified."""
    rows = [(PART + "-ASSY", "R1", 10, PART, origin, "Certificate of Origin", "2020-01-01",
             "2099-12-31", "Invented directory supplier", "SYN-DIR-SUP", "SYN-DIR-LOT")
            for origin in ("China", "Canada", None)]
    return book(((SHEET, (DECLARATION, *rows)),))


def observe_origin_choices(page, capture):
    """Select both distinguishable rows from the public labels on the private table and verify their own citations."""
    main = page.get_by_role("navigation", name="Main", exact=True)
    if not main.is_visible():
        page.get_by_role("button", name="Open navigation", exact=True).click()
    main.get_by_role("link", name="Certificates", exact=True).click()
    search = page.get_by_role("searchbox", name="Search", exact=True)
    search.fill(PART)
    page.get_by_role("button", name="Apply filters", exact=True).click()
    table = page.get_by_role("table", name="Certificates", exact=True)
    entries = table.get_by_role("row").filter(has=page.get_by_role("link", name=re.compile(f"^{PART} ")))
    expect(entries).to_have_count(3)
    expect(entries.get_by_role("link", name=re.compile("Declared origin:"))).to_have_count(3)
    absent = entries.filter(has=page.get_by_text("Not identified in this summary", exact=True))
    expect(absent).to_have_count(1)
    for literal in ("China", "Canada"):
        expect(absent.get_by_text(literal, exact=True)).to_have_count(0)
    capture(page, "mobile-certificate-printed-origins")
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
    for literal, physical_cell in (("Canada", "E3"), ("China", "E2")):
        row = entries.filter(has=page.get_by_text(literal, exact=True))
        expect(row).to_have_count(1)
        open_row = row.get_by_role("link", name=f"{PART} Declared origin: {literal}", exact=True)
        box = open_row.get_by_text(literal, exact=True).bounding_box()
        assert box and box["x"] >= 0 and box["x"] + box["width"] <= page.viewport_size["width"]
        open_row.press("Enter")
        facts = page.get_by_role("table", name="Selected source row", exact=True)
        fact = facts.get_by_role("row").filter(has=page.get_by_text("Declared origin", exact=True))
        expect(fact.locator("td").filter(has_text=re.compile(f"^{literal}$"))).to_be_visible()
        expect(fact.get_by_role("link", name=f"{SHEET} · {physical_cell}", exact=True)).to_be_visible()
        page.get_by_role("link", name="Back to Certificates", exact=True).click()
        expect(search).to_have_value(PART)
        expect(open_row).to_be_focused()
