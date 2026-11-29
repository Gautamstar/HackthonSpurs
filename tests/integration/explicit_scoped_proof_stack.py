"""Prepare and clone the explicitly authorized synthetic V2 PostgreSQL+originals only."""
from hashlib import file_digest
import json
import os
from pathlib import Path
import re
import subprocess

from observation_test_environment import configure
from scoped_product_floor_fixture import docker
from origin_vault_directory_cases import stack

ORIGINAL_DB = "documents"
CLONE_DB = "scoped_proof_clone"


def start(cleanup, private_dir):
    """Build disabled V2 in a random fixture project and return its exact API image ID."""
    configure()
    stack.ENV["UPLOAD_MAX_BYTES"] = "262144"
    proof = Path(private_dir) / "proof-compose.yaml"
    proof.write_text("""
services:
  api:
    environment:
      ProductProof__ScopedWritesEnabled: ${SPURS_PROOF_ENABLE:-false}
      ConnectionStrings__Documents: "Host=postgres;Database=${SPURS_SCOPE_DB:-documents};Username=documents;Timeout=5;Command Timeout=10"
volumes:
  originals:
    name: ${SPURS_SCOPE_ORIGINALS:?Set exact disposable originals volume}
""", encoding="utf-8")
    stack.ENV["COMPOSE_FILE"] += os.pathsep + str(proof)
    stack.ENV["SPURS_SCOPE_ORIGINALS"] = f"{stack.PROJECT}_originals"
    cleanup(teardown)
    stack.compose("up", "--build", "-d", "--wait", "--wait-timeout", "180",
                  "postgres", "api", "workbook-worker")
    stack.DocumentsAPI.ready()
    return api_image()


def api_image():
    """Read the Docker image ID of the running fixture API, not a potentially mutable tag."""
    container = stack.compose("ps", "-q", "api", capture=True).strip()
    return docker("inspect", container, "--format", "{{.Image}}")


def sql(statement, db=ORIGINAL_DB):
    """Execute controlled synthetic SQL only in the random Compose project's PostgreSQL service."""
    assert db in (ORIGINAL_DB, CLONE_DB) and stack.PROJECT.startswith("spurs-test-")
    return stack.compose("exec", "-T", "postgres", "psql", "-XAtq", "-v", "ON_ERROR_STOP=1",
                         "-U", "documents", "-d", db, capture=True, stdin=statement).strip()


def switch():
    """Apply the actual operator-only script through psql for this disposable database, never by API boot."""
    assert sql("SELECT count(*) FROM private_proof_switch;") == "0"
    script = (stack.ROOT / "deploy/scoped-proof-switch.sql").read_text(encoding="utf-8")
    sql(script)
    assert sql("SELECT count(*) FROM private_proof_switch;") == "1"


def retained_floor():
    """Require independent source, image and archive pins before loading any private test fallback."""
    manifest = Path(os.environ["SPURS_SCOPE_FLOOR_MANIFEST"]).resolve(strict=True)
    commit = os.environ["SPURS_SCOPE_FLOOR_SOURCE"]
    archive_hash = os.environ["SPURS_SCOPE_FLOOR_ARCHIVE_SHA256"]
    image = os.environ["SPURS_SCOPE_FLOOR_IMAGE"]
    metadata = json.loads(manifest.read_text(encoding="utf-8"))
    if (not re.fullmatch("[0-9a-f]{40}", commit) or not re.fullmatch("[0-9a-f]{64}", archive_hash) or
            not re.fullmatch("sha256:[0-9a-f]{64}", image) or
            (metadata.get("floorCommit"), metadata.get("archiveSha256"), metadata.get("image")) != (commit, archive_hash, image)):
        raise ValueError("The retained floor does not match the independently pinned source, archive and image.")
    archive = (manifest.parent / metadata["archive"]).resolve(strict=True)
    if archive.parent != manifest.parent or archive.name != metadata["archive"] or archive.suffix != ".tar":
        raise ValueError("The retained image must be a local archive beside its manifest.")
    with archive.open("rb") as stream:
        assert file_digest(stream, "sha256").hexdigest() == metadata["archiveSha256"]
    subprocess.run(["docker", "image", "load", "-i", str(archive)], cwd=stack.ROOT, env=stack.ENV, check=True,
                   stdout=subprocess.DEVNULL)
    assert docker("image", "inspect", metadata["image"], "--format", "{{.Id}}") == metadata["image"]
    return metadata["image"]


def activate(image, flag, clone=False):
    """Restart only the API as image against the selected fixture DB and original objects."""
    stack.ENV["SPURS_PROOF_ENABLE"] = "true" if flag else "false"
    stack.ENV["SPURS_SCOPE_DB"] = CLONE_DB if clone else ORIGINAL_DB
    stack.ENV["SPURS_SCOPE_ORIGINALS"] = f"{stack.PROJECT}_{'scopeclone' if clone else 'originals'}"
    docker("tag", image, f"{stack.PROJECT}-api:latest")
    stack.compose("up", "--no-build", "--no-deps", "--force-recreate", "-d", "--wait", "api")
    stack.DocumentsAPI.ready()
    assert api_image() == image, (api_image(), image)
    return stack.DocumentsAPI.cookie


def clone_exact():
    """Pause the private fixture and restore isolated copies of its populated DB and immutable original objects."""
    stack.compose("stop", "workbook-worker", "api")
    stack.compose("exec", "-T", "postgres", "pg_dump", "-Fc", "-U", "documents", "-d", ORIGINAL_DB,
                  "-f", "/tmp/scope-fixture.dump")
    sql(f"CREATE DATABASE {CLONE_DB};")
    stack.compose("exec", "-T", "postgres", "pg_restore", "--exit-on-error", "--single-transaction",
                  "--no-owner", "--no-acl", "-U", "documents", "-d", CLONE_DB, "/tmp/scope-fixture.dump")
    base_volume = f"{stack.PROJECT}_originals"
    target_volume = f"{stack.PROJECT}_scopeclone"
    docker("volume", "create", "--label", f"com.docker.compose.project={stack.PROJECT}",
           "--label", "com.docker.compose.volume=originals", target_volume)
    docker("run", "--rm", "--network", "none", "--user", "0:0", "-v", f"{base_volume}:/source:ro",
           "-v", f"{target_volume}:/target", f"{stack.PROJECT}-postgres-vector",
           "sh", "-c", "cp -a /source/. /target/")


def digest(db):
    """Fingerprint actual proof/review ledgers across the original and clone without modifying any rows."""
    return sql("""
        SELECT encode(sha256(convert_to(jsonb_build_array(
            (SELECT jsonb_agg(to_jsonb(x) ORDER BY id) FROM private_product_scopes x),
            (SELECT jsonb_agg(to_jsonb(x) ORDER BY id) FROM private_product_lines x),
            (SELECT jsonb_agg(to_jsonb(x) ORDER BY id) FROM private_product_links x),
            (SELECT jsonb_agg(to_jsonb(x) ORDER BY line_id,field,version) FROM private_product_reliance x),
            (SELECT jsonb_agg(to_jsonb(x) ORDER BY operation_id) FROM private_proof_case_actions x),
            (SELECT jsonb_agg(to_jsonb(x) ORDER BY "DocumentId","AssertionId","Version") FROM candidate_review_decisions x)
        )::text,'UTF8')),'hex');
        """, db)


def teardown():
    """Remove only generated fixture resources and both explicitly named private originals volumes."""
    stack.compose("down", "-v", "--remove-orphans", "--rmi", "local")
    for suffix in ("originals", "scopeclone"):
        name = f"{stack.PROJECT}_{suffix}"
        if name in docker("volume", "ls", "--format", "{{.Name}}").splitlines():
            docker("volume", "rm", name)
