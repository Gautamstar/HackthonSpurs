"""Measure the revision-bound Origin Vault baseline, not a mission acceptance verdict."""
import argparse
from contextlib import ExitStack
import json
import os
from pathlib import Path
import secrets
import subprocess
import time
import uuid
from urllib.parse import urlencode

from document_fixtures import form
from origin_vault_coverage_probe import coverage_probe
from origin_vault_fixtures import originals
from origin_vault_metrics import load_oracle, measure_pdf, measure_workbook
import test_document_api as stack
from workspace_client import REQUEST_HEADER, api_json, call, session

TRACKER = "/api/product-lines/tracker"


def configure():
    """Exclude developer provider/storage variables and use only a disposable project."""
    excluded = ("SPUR_", "AWS_", "S3_", "AUTHDEMO")
    for key in [key for key in stack.ENV if key.upper().startswith(excluded)]:
        stack.ENV.pop(key)
    stack.ENV.update(
        COMPOSE_FILE=os.pathsep.join(("compose.yaml", "tests/integration/compose.test-base.yaml")),
        COMPOSE_DISABLE_ENV_FILE="1",
        UPLOAD_MAX_BYTES="262144",
        SPUR_BASE_URL="http://127.0.0.1:9",
        SPUR_CHAT_BASE_URL="http://127.0.0.1:9",
    )
    if subnet := stack.ENV.get("SPURS_TEST_SUBNET"):
        stack.ENV["COMPOSE_FILE"] += os.pathsep + "compose.subnet.yaml"
        stack.ENV["SPURS_SUBNET"] = subnet


def request(cookie, path, data=None, status=200):
    """Assert the expected HTTP status for a synthetic relative request and return its body."""
    got, _, payload = api_json(stack.DocumentsAPI.base, path, data, cookie)
    if got != status:
        raise AssertionError(f"Expected HTTP {status}, got {got} ({(payload or {}).get('code')}).")
    return payload


def upload(cookie, name, kind, data, key):
    """Admit one local multipart original with explicit idempotency key and no OCR header."""
    body, content_type = form([("file", name, kind, data)])
    return call(stack.DocumentsAPI.base, "/api/documents", body, {
        "Cookie": cookie, **REQUEST_HEADER, "Content-Type": content_type, "Idempotency-Key": key,
    })


def admit(name, kind, content, reader):
    """Confirm reader denial and return the admin receipt after byte-identical replay."""
    key = str(uuid.uuid4())
    assert upload(reader, name, kind, content, key)[0] == 403
    admin = stack.DocumentsAPI.cookie
    status, _, receipt = upload(admin, name, kind, content, key)
    assert status == 202, (name, status, receipt)
    same, _, replay = upload(admin, name, kind, content, key)
    assert (same, replay["id"]) == (202, receipt["id"])
    return receipt["id"]


def await_terminal(reader, docs):
    """Poll a bounded interval for terminal reads in the given name-to-receipt mapping."""
    stop = time.monotonic() + 90
    while True:
        states = {name: request(reader, "/api/documents/" + doc) for name, doc in docs.items()}
        if all(d["state"] in ("Completed", "Failed") for d in states.values()) or time.monotonic() >= stop:
            return states
        time.sleep(1)


def measure(reader, fixture_name, route, receipt, oracle):
    """Measure one terminal receipt against its annotated originals before review."""
    row = {"appState": receipt["state"], "attempt": receipt["attempt"]}
    request(None, route + "/result", status=401)
    if receipt["state"] != "Completed":
        return row
    result = request(reader, route + "/result")
    projections = request(reader, route + "/candidates")["assertions"]
    index = request(reader, route + "/index-status")
    assert index["state"] == "NotApplicable"
    row.update(readerVersion=result["readerVersion"], indexState=index["state"],
               warnings=[{"code": w["code"], "locator": w.get("locator")} for w in result["warnings"]])
    if fixture_name == oracle["pdf"]["source"]:
        return row | measure_pdf(oracle["pdf"], result, projections)
    return row | measure_workbook(oracle["workbooks"][fixture_name], result, projections)


def baseline_tracker(reader, docs, oracle):
    """Measure pre-review numeric fields on both manually selected exact tracker scopes."""
    bom = docs[oracle["coverage"]["source"]]
    path = TRACKER + "/scopes?" + urlencode({"bomReceiptId": bom})
    scopes = request(reader, path)["scopes"]
    scopes_by_id = {(s["productKey"], s["revision"]): s for s in scopes}
    rows = []
    for product, revision in (("SYNTH-ROTOR-01", "R1"), ("SYNTH-ROTOR-02", "R2")):
        if (product, revision) not in scopes_by_id:
            rows.append({"product": product, "revision": revision, "discovered": False})
            continue
        view = request(reader, TRACKER + "?" + urlencode(dict(productKey=product, revision=revision, bomReceiptId=bom)))
        rows.append({"product": product, "revision": revision, "discovered": True,
                     "lineCount": len(view["lines"]), "totalValue": view["totalValue"],
                     "evidenceCoveragePercent": view["evidenceCoveragePercent"],
                     "regionalEvidencePercent": view["regionalEvidencePercent"]})
    return rows


def bootstrap_reader():
    """Create one reader in the disposable workspace and sign in separately."""
    password = secrets.token_urlsafe(30)
    username = "qa-reader"
    request(stack.DocumentsAPI.cookie, "/api/users",
            dict(username=username, password=password, displayName="Synthetic reader", role="reader"), status=201)
    return session(stack.DocumentsAPI.base, username, password)


def run(oracle):
    """Build and measure the real API, PostgreSQL, native XLSX and image-only PDF worker."""
    configure()
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=stack.ROOT, text=True).strip()
    with ExitStack() as done:
        done.callback(stack.compose, "--profile", "local-pdf", "down", "-v", "--remove-orphans", "--rmi", "local")
        stack.compose("--profile", "local-pdf", "up", "--build", "-d", "--wait", "--wait-timeout", "180",
                      "api", "workbook-worker", "pdf-worker")
        stack.DocumentsAPI.ready()
        reader = bootstrap_reader()
        docs = {name: admit(name, media, data, reader) for name, (media, data) in originals().items()}
        states = await_terminal(reader, docs)
        docs_view = request(reader, "/api/documents?limit=25")
        assert {item["id"] for item in docs_view["items"]} == set(docs.values())
        measures = {name: measure(reader, name, f"/api/documents/{doc}", states[name], oracle)
                    for name, doc in docs.items()}
        tracker = baseline_tracker(reader, docs, oracle)
        coverage = coverage_probe(request, stack.DocumentsAPI.base, stack.DocumentsAPI.cookie, reader, docs)
        return {"revision": revision, "documents": measures, "listedReceipts": len(docs_view["items"]),
                "receiptSummaryKeys": sorted(docs_view["items"][0]),
                "testEnvironment": "real API and PostgreSQL, local XLSX and PDF lanes, isolated synthetic data",
                "trackerBeforeReview": tracker, "coverageExperiment": coverage}


def main():
    """Write the synthetic measured baseline to a new requested file."""
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("output", type=Path)
    args = p.parse_args()
    result = run(load_oracle())
    with args.output.open("x", encoding="utf-8") as out:
        json.dump(result, out, ensure_ascii=False, indent=2)
        out.write("\n")


if __name__ == "__main__":
    main()
