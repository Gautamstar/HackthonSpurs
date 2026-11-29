"""Explicit opt-in: authenticate to a verified public staging origin and OCR one invented PNG. No production default."""
import hashlib
import io
import os
import re
import time
import uuid
from urllib.parse import urlsplit

from PIL import Image, ImageDraw, ImageFont
from playwright.sync_api import expect, sync_playwright


def synthetic_page():
    """Render an invented reference using an ordinary system font, never local customer data."""
    image = Image.new("RGB", (700, 140), "white")
    draw = ImageDraw.Draw(image)
    try:
        font = ImageFont.truetype("arial.ttf", 48)
    except OSError:
        font = ImageFont.truetype("DejaVuSans.ttf", 48)
    draw.text((28, 32), "STAGING TEST 4816", fill="black", font=font)
    out = io.BytesIO()
    image.save(out, format="PNG")
    return out.getvalue()


def verify(base, username, password):
    """Use the actual UI at base with the staging account; check the persisted OCR result, then sign out."""
    url = urlsplit(base)
    assert url.scheme == "https" and url.netloc == os.environ["EXPECTED_STAGING_HOST"]
    assert not url.path and not url.query and not url.fragment and not url.username
    with sync_playwright() as driver:
        browser = driver.chromium.launch(channel=os.environ.get("SPURS_BROWSER_CHANNEL"))
        page = browser.new_page(locale="en-US")
        page.route("**/*", lambda route: route.continue_() if urlsplit(route.request.url).netloc == url.netloc else route.abort())
        assert page.request.get(base + "/api/auth/me", max_redirects=0).status == 401
        page.goto(base + "/#/documents")
        page.get_by_label("Username").fill(username)
        page.get_by_label("Password", exact=True).fill(password)
        with page.expect_response(lambda r: r.url == base + "/api/auth/login") as login:
            page.get_by_role("button", name="Sign in").click()
        assert login.value.status == 200
        assert page.request.get(base + "/api/auth/me").status == 200
        print("Public HTTPS login 200; authenticated session verified", flush=True)
        data = synthetic_page()
        page.locator("#document-file").set_input_files({"name": "staging-smoke.png", "mimeType": "image/png", "buffer": data})
        with page.expect_response(lambda r: r.url == base + "/api/documents" and r.request.method == "POST",timeout=95000) as upload:
            page.get_by_role("button", name="Upload and process", exact=True).click()
        assert upload.value.request.headers.get("x-ocr-provider") == "spur"
        assert upload.value.status == 202, f"Upload HTTP {upload.value.status}"
        doc = str(uuid.UUID(upload.value.json()["id"]))
        receipt = "/api/documents/" + doc
        assert upload.value.headers["location"] == receipt
        print(f"Upload 202: {doc}; synthetic SHA256: {hashlib.sha256(data).hexdigest()}", flush=True)
        until = time.monotonic() + 280
        state = None
        while time.monotonic() < until:
            status = page.request.get(base + receipt)
            assert status.status == 200
            state = status.json()["state"]
            if state in ("Completed", "Failed"):
                break
            time.sleep(2)
        assert state == "Completed", f"OCR did not complete: {state}"
        result = page.request.get(base + receipt + "/result")
        assert result.status == 200
        text = " ".join(f.get("text", "") for f in result.json()["fragments"])
        assert re.search(r"STAGING\s+TEST\s+4816", text, re.I)
        page.get_by_role("link", name="Technical reading", exact=True).click()
        if result.json()["readerVersion"].startswith("spur/1:"):
            expect(page.get_by_role("textbox", name="OCR transcript · Page 1")).to_have_value(re.compile(r"4816"), timeout=30000)
        else:
            expect(page.locator("#reading-page-1")).to_contain_text("4816", timeout=30000)
        print("OCR completed, result 200, verified STAGING TEST 4816 in API and UI", flush=True)
        logout = page.request.post(base + "/api/auth/logout", headers={"X-Workspace-Request": "1"})
        assert logout.status == 204 and page.request.get(base + "/api/auth/me").status == 401
        browser.close()


if __name__ == "__main__":
    verify(os.environ["STAGING_ORIGIN"], os.environ["STAGING_USERNAME"], os.environ["STAGING_PASSWORD"])
