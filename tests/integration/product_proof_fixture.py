"""Real, isolated product-proof test workspace. Only invented native workbooks are used."""
import os
import subprocess
import uuid
from pathlib import Path
from xml.sax.saxutils import escape

from document_fixtures import form
from printed_fixtures import office
from workspace_client import REQUEST_HEADER, call, session

ROOT = Path(__file__).resolve().parents[2]


def workspace(cleanup):
    """Build a uniquely named loopback-only stack and register teardown of its own volumes."""
    project = "spurs-proof-" + uuid.uuid4().hex[:12]
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith(
        ("COMPOSE_", "SPUR_", "AUTH__", "POSTGRES_", "LOCAL_DEMO_"))}
    env.update(COMPOSE_DISABLE_ENV_FILE="1", LOCAL_DEMO_PORT="0")
    cmd = ["docker", "compose", "-p", project, "-f", "compose.demo.yaml"]
    if subnet := env.get("SPURS_TEST_SUBNET"):
        env["SPURS_SUBNET"] = subnet
        cmd.extend(["-f", "compose.subnet.yaml"])

    def compose(*args, capture=False):
        """Run args in the isolated fixture project; optionally return stdout."""
        return subprocess.run([*cmd, *args], cwd=ROOT, env=env, check=True, text=True,
                              stdout=subprocess.PIPE if capture else None).stdout

    cleanup(compose, "down", "-v", "--rmi", "local")
    compose("up", "--build", "-d", "--wait", "--wait-timeout", "180", "web", "workbook-worker")
    base = "http://" + compose("port", "web", "8080", capture=True).strip()
    return base, compose


def login(base, reader=False):
    """Authenticate with the published synthetic demo accounts, never a real workspace."""
    return session(base, "demo.lector", "LocalDemo-Reader-2026") if reader else session(
        base, "demo.admin", "LocalDemo-Admin-2026")


def workbook(code, lot="LOT-A"):
    """Build one synthetic, reproducible row of identifiers and an HS value."""
    headings = ["Product", "Line", "Part", "Lot", "Supplier ID", "HS code"]
    values = ["PROD-42", "LINE-1", "PART-7", lot, "SUP-9", code]
    rows = []
    for n, row in enumerate((headings, values), 1):
        cells = [f'<c r="{chr(65 + i)}{n}" t="inlineStr"><is><t>{escape(v)}</t></is></c>'
                 for i, v in enumerate(row)]
        rows.append(f'<row r="{n}">{"".join(cells)}</row>')
    return office("xlsx", "".join(rows))


def upload(base, cookie, name, code, lot="LOT-A"):
    """Submit invented XLSX bytes to the real native worker; return the receipt ID."""
    _, mime, data, _ = workbook(code, lot)
    body, content_type = form([("file", name, mime, data)])
    status, _, result = call(base, "/api/documents", body, {
        "Cookie": cookie, "Content-Type": content_type, "Idempotency-Key": str(uuid.uuid4()), **REQUEST_HEADER})
    if status != 202:
        raise AssertionError(f"Fixture upload failed: {status} {result}")
    return result["id"]
