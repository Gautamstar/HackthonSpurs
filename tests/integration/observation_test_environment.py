"""Prepare an isolated PostgreSQL, API and worker upgrade with committed synthetic baseline images."""
from pathlib import Path
import json
import os
import subprocess
from tempfile import TemporaryDirectory
import time
import uuid
from zipfile import ZipFile

from document_fixtures import form
from origin_vault_fixtures import XLSX, clean_bom
import test_document_api as stack

BASE = "c0ab391925fc1e0bcb45222e97869c1b0af9787d"
MIGRATION = "20261129080000_DocumentObservationProjection"


def configure():
    """Use only disposable Compose services and remove unrelated operator settings."""
    safe = ("PATH", "PATHEXT", "SYSTEMROOT", "WINDIR", "TEMP", "TMP", "PROGRAMDATA", "USERPROFILE",
            "APPDATA", "LOCALAPPDATA", "HOME", "HOMEDRIVE", "HOMEPATH", "PROGRAMFILES", "PROGRAMFILES(X86)",
            "PROGRAMW6432", "SYSTEMDRIVE", "DOCKER_HOST", "DOCKER_CONTEXT", "DOCKER_CONFIG")
    parent = {k: v for k, v in stack.ENV.items() if k.upper() in safe}
    fixture = {k: stack.ENV[k] for k in ("POSTGRES_PASSWORD", "API_PORT", "UPLOAD_MAX_BYTES",
                                       "Auth__BootstrapUsername", "Auth__BootstrapPassword")}
    files = ["compose.yaml", "tests/integration/compose.test-base.yaml", "tests/integration/compose.observation-test.yaml"]
    if subnet := os.getenv("SPURS_TEST_SUBNET"):
        files.append("compose.subnet.yaml")
        parent["SPURS_SUBNET"] = subnet
    stack.ENV.clear()
    stack.ENV.update(parent, **fixture, COMPOSE_FILE=os.pathsep.join(files),
                     COMPOSE_DISABLE_ENV_FILE="1", SPUR_BASE_URL="http://127.0.0.1:9",
                     SPUR_CHAT_BASE_URL="http://127.0.0.1:9")


def build_legacy():
    """Build only the old source code exported from BASE, not a sibling workspace or external deployment."""
    local = stack.ROOT / ".local"
    local.mkdir(exist_ok=True)
    with TemporaryDirectory(prefix="observations-baseline-", dir=local) as temp:
        archive = Path(temp) / "baseline.zip"
        subprocess.run(["git", "archive", "--format=zip", "-o", archive, BASE, "backend", ".dockerignore"],
                       cwd=stack.ROOT, check=True)
        with ZipFile(archive) as source:
            source.extractall(temp)
        archive.unlink()
        for role, project in (("api", "Api"), ("workbook-worker", "Worker")):
            dockerfile = f"backend/Hosts/HackthonSpurs.{project}/Dockerfile"
            target = ["--target", "fixture"] if role == "workbook-worker" else []
            subprocess.run(["docker", "build", "-f", dockerfile, *target, "-t", f"{stack.PROJECT}-{role}", "."],
                           cwd=temp, env=stack.ENV, check=True)


def start_legacy():
    """Start the pre-migration application and reader against a new empty database."""
    configure()
    build_legacy()
    stack.compose("up", "--build", "-d", "--wait", "postgres")
    stack.compose("up", "--no-build", "--no-deps", "-d", "--wait", "api", "workbook-worker")
    stack.DocumentsAPI.ready()
    assert int(stack.sql('SELECT count(*) FROM "__EFMigrationsHistory";')) == 9
    assert stack.sql("SELECT to_regclass('document_observation_runs') IS NULL;") == "t"


def upload(name, key=None):
    """Upload the independently annotated clean workbook as name, reusing key only for deliberate replays."""
    body, content_type = form([("file", name, XLSX, clean_bom())])
    status, _, payload = stack.DocumentsAPI.http(
        "/api/documents", body, {"Content-Type": content_type, "Idempotency-Key": key or str(uuid.uuid4())})
    assert status == 202, (status, payload)
    return uuid.UUID(payload["id"])


def wait_for(callback, seconds=90):
    """Return the first truthy callback result within the bounded test interval."""
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        value = callback()
        if value:
            return value
        time.sleep(0.5)
    raise AssertionError("The expected synthetic queue state was not reached before the deadline.")


def wait_for_reading(receipt):
    """Wait for a terminal local reading of receipt and fail rather than treating an unread document as a result."""
    def completed():
        """Return true only for a successful receipt."""
        status, _, value = stack.DocumentsAPI.http(f"/api/documents/{receipt}")
        assert (status, value["state"]) != (200, "Failed"), value
        return status == 200 and value["state"] == "Completed"

    wait_for(completed)


def technical_digest(receipt):
    """Compute the digest of the old technical result plus receipt fingerprint for before/after comparison."""
    return stack.sql(f"""
        SELECT concat(encode(sha256(convert_to("ResultJson"::text, 'UTF8')), 'hex'), '/', "Sha256")
        FROM document_jobs WHERE "Id" = '{receipt}';
        """)


def terminal_run(receipt):
    """Return the one version-1 terminal run summary without reading any private text."""
    result = stack.sql(f"""
        SELECT json_build_object('attempt', attempt, 'fingerprint', source_fingerprint,
            'outcome', outcome, 'issues', issues, 'rows', row_count, 'fields', field_count)
        FROM document_observation_runs
        WHERE document_id = '{receipt}' AND projection_version = 1 AND queue_state = 'terminal';
        """)
    return json.loads(result) if result else None
