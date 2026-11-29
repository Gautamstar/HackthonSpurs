"""Browser steps for synthetic upload and durable candidate review against the real API."""
import re
import time
from playwright.sync_api import expect

from product_proof_fixture import workbook
from workspace_client import api_json


def signed_page(browser, base, cookie):
    """Create a clean browser with only the given server-issued cookie, no bookmarks or mocks."""
    context = browser.new_context(locale="en-US")
    name, value = cookie.split("=", 1)
    context.add_cookies([dict(name=name, value=value, url=base)])
    return context.new_page()


def submit(page, base, code, name):
    """Upload an actual native workbook using only the Documents UI; return the server receipt."""
    page.goto(base + "/#/documents")
    _, mime, data, _ = workbook(code)
    page.locator('input[type="file"]').first.set_input_files(dict(name=name, mimeType=mime, buffer=data))
    with page.expect_response(lambda r: r.request.method == "POST" and r.url.endswith("/api/documents")) as sent:
        page.get_by_role("button", name="Upload document locally", exact=True).click()
    assert sent.value.status == 202, sent.value.status
    return sent.value.json()["id"]


def summaries(base, cookie, doc):
    """Poll the actual reading and review endpoints, never seeding or editing the database."""
    path = "/api/documents/" + doc
    for _ in range(100):
        status, _, reading = api_json(base, path, cookie=cookie)
        assert status == 200 and reading["state"] != "Failed", reading
        if reading["state"] == "Completed":
            break
        time.sleep(.25)
    status, _, result = api_json(base, path + "/reviews", cookie=cookie)
    assert status == 200, result
    by_field = {i["source"]["field"]: i for i in result["items"]}
    assert set(by_field) == {"productId", "lineId", "partId", "lotId", "supplierId", "suggestedHs"}, by_field.keys()
    return by_field


def review_row(page, base, doc, items, corrected=None):
    """Find the receipt in Review inventory and review a complete, cited synthetic row."""
    page.goto(base + "/#/review")
    link = page.locator(f'a[href="#/review/{doc}"]').first
    expect(link).to_be_visible()
    link.click()
    for field, item in items.items():
        assertion = item["assertionId"]
        page.locator(f'li[data-assertion-id="{assertion}"] a').click()
        panel = page.locator(f'section[data-assertion-id="{assertion}"]')
        with page.expect_response(lambda r: r.request.method == "POST" and r.url.endswith("/decisions")) as event:
            if corrected is not None and field == "suggestedHs":
                panel.get_by_role("button", name="Correct", exact=True).click()
                panel.get_by_label(re.compile("Corrected value", re.I)).fill(corrected)
                panel.get_by_label(re.compile("Reason", re.I)).fill("Checked the original synthetic drawing")
                panel.get_by_role("button", name="Save correction").click()
            else:
                panel.get_by_role("button", name="Accept", exact=True).click()
        assert event.value.status in (200, 201), event.value.status
        expect(panel.locator("[data-reviewed-value]")).to_contain_text(
            corrected if field == "suggestedHs" and corrected else item["source"]["normalizedValue"])


def references(items):
    """Build receipt-assertion references after the test recorded exactly one review per field."""
    return [{"assertionId": i["assertionId"], "version": 1} for i in items.values()]
