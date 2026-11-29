"""Black-box negative controls run inside the same isolated synthetic product-proof workspace."""
import uuid
from concurrent.futures import ThreadPoolExecutor
from playwright.sync_api import expect

from product_proof_browser import references, summaries
from product_proof_fixture import upload
from workspace_client import api_json


def verify_wrong_lot(test, path):
    """Even omitting an incompatible lot cannot make the rest of a physical row support this line."""
    base, cookie = test.base, test.admin
    receipt = upload(base, cookie, "separate-lot.xlsx", "7318.15", lot="LOT-B")
    row = summaries(base, cookie, receipt)
    for i in row.values():
        test.api(f'/api/documents/{receipt}/reviews/{i["assertionId"]}/decisions',
                 dict(operationId=str(uuid.uuid4()), expectedVersion=0, action="accept"))
    source = dict(documentId=receipt, assertions=references({k: v for k, v in row.items() if k != "lotId"}))
    before = test.api(path)
    test.api(path + "/links", dict(operationId=str(uuid.uuid4()), reason="Synthetic wrong-lot control",
                                   source=source), wanted=(409,))
    test.assertEqual(before, test.api(path))


def verify_public_boundary(test, private_reason):
    """Anonymous callers cannot read evidence; the public synthetic passport makes no product API calls."""
    for path in ("/api/documents", "/api/product-lines"):
        test.assertEqual(api_json(test.base, path)[0], 401)
    public = test.browser.new_context(locale="en-US")
    try:
        page = public.new_page()
        observed = []
        page.on("request", lambda req: observed.append(req.url))
        page.goto(test.base + "/#/p/PROD-42?share=0,1")
        expect(page.get_by_text("No passport is published for PROD-42.")).to_be_visible()
        test.assertNotIn(private_reason, page.locator("body").inner_text())
        test.assertFalse(any("/api/product-lines" in url or "/api/documents" in url for url in observed))
    finally:
        public.close()


def verify_duplicate(test, path):
    """A separate receipt for identical bytes is not a second independent source."""
    receipt = upload(test.base, test.admin, "alias-of-first.xlsx", "7318.15")
    items = summaries(test.base, test.admin, receipt)
    for row in items.values():
        test.api(f'/api/documents/{receipt}/reviews/{row["assertionId"]}/decisions',
                 dict(operationId=str(uuid.uuid4()), expectedVersion=0, action="accept"))
    evidence = dict(documentId=receipt, assertions=references(items))
    test.api(path + "/links", dict(operationId=str(uuid.uuid4()), reason="Duplicate bytes control",
                                   source=evidence), wanted=(409,))


def verify_serialization(test, path, revision):
    """Race two admins' writes against the same head and page history beyond the recent-five window."""
    # Two independent operations from the authenticated administrator, no blind overwrite.
    def proposal(version):
        """Create a fresh unresolved event against the supplied known head version."""
        return dict(operationId=str(uuid.uuid4()), field="suggestedHs", revision=revision,
                    expectedVersion=version, action="unresolved", reason="Pending synthetic supplier review")

    def send(input_data):
        """Send this competing operation without retrying a stale expected version."""
        return api_json(test.base, path + "/reliance", data=input_data, cookie=test.admin)[0]

    with ThreadPoolExecutor(max_workers=2) as pool:
        outcomes = list(pool.map(send, [proposal(1), proposal(1)]))
    test.assertEqual(sorted(outcomes), [200, 409])
    for version in range(2, 7):
        test.api(path + "/reliance", proposal(version))
    first = test.api(path + "/history?field=suggestedHs&afterVersion=0&limit=3")
    rest = test.api(path + "/history?field=suggestedHs&afterVersion=3&limit=4")
    test.assertEqual([e["version"] for e in first + rest], list(range(1, 8)))
