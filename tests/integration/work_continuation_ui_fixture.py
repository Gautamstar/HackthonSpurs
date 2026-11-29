"""Fixtures for real, same-origin browser checks of authorized work continuation."""
from secrets import token_urlsafe
from urllib.parse import urlencode, urlsplit
from uuid import uuid4

from playwright.sync_api import expect

from origin_vault_coverage_probe import review_row
from workspace_client import api_json, session

CONTINUATION = "/api/workspace/continuation"


def account(base, admin, role="admin"):
    """Create one invented account through the authenticated workspace API."""
    username, password = "browser-work-" + uuid4().hex[:10], token_urlsafe(32)
    data = dict(username=username, password=password, role=role, displayName="Invented work operator")
    status, _, _ = api_json(base, "/api/users", data, admin)
    assert status == 201, status
    return username, password


def sign_in(page, target, credentials):
    """Fill the real authorization form in a clean browser without injecting state or cookies."""
    page.goto(target)
    form = page.get_by_role("form", name="Sign in")
    expect(form).to_be_visible()
    form.get_by_label("Username").fill(credentials[0])
    form.get_by_label("Password").fill(credentials[1])
    form.get_by_role("button", name="Sign in", exact=True).click()


def current_row(base, cookie, receipt, sheet, physical_row):
    """Select a current provisional row by the independently known physical sheet and row."""
    cursor = None
    for _ in range(20):
        path = f"/api/documents/{receipt}/observations?limit=10"
        if cursor:
            path += "&" + urlencode(dict(cursor=cursor))
        status, _, page = api_json(base, path, cookie=cookie)
        assert status == 200, status
        for row in page["items"]:
            location = row["locator"]
            if location.get("sheet") == sheet and location.get("row") == physical_row:
                return dict(kind="row", documentId=receipt, rowKey=row["rowKey"],
                            projectionVersion=page["projectionVersion"]), row
        cursor = page["nextCursor"]
        if cursor is None:
            break
    raise AssertionError("The independently selected synthetic physical row was not found.")


def review_target(base, cookie, row, sheet, physical_row):
    """Locate an unreviewed workbook Part ID for the exact fixture sheet and row, never by value alone."""
    def request(current, path):
        """Read one real review page using the given workspace session."""
        status, _, data = api_json(base, path, cookie=current)
        assert status == 200, status
        return data

    claim = review_row(request, cookie, row["documentId"], sheet, physical_row)["partId"]
    assert claim["version"] == 0
    return row | dict(kind="review", assertionId=claim["assertionId"], assertionVersion=claim["version"])


def row_address(target, issue=False):
    """Encode only one verified test row and its optional exact selected issue."""
    args = dict(rowKey=target["rowKey"], projectionVersion=target["projectionVersion"])
    if issue:
        args["issue"] = target["issueCode"]
    return f"/#/documents/{target['documentId']}/fiche?" + urlencode(args)


def operation(version, target):
    """Build a new explicit operation for version and target."""
    return dict(expectedVersion=version, operationId=str(uuid4()), target=target)


def continuation_response(response, method):
    """Match one actual work continuation HTTP response with the requested method."""
    return urlsplit(response.url).path == CONTINUATION and response.request.method == method


def session_for(base, credentials):
    """Open a separate authorized API test session for the same invented account."""
    return session(base, *credentials)
