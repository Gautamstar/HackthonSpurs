"""Build exact old and expanded floor images and model post-switch rows only in an isolated fixture database."""
from hashlib import sha256
from pathlib import Path
import json
import os
import subprocess
from uuid import uuid4

import observation_test_environment as environment
from origin_vault_directory_cases import R1, exact_row, request, stack
from origin_vault_fixtures import DECLARATION, FIELDS, XLSX, book

V0 = "c55e3502797a305bdfa9140ab0fa016d8d8a80ee"
FLOOR_MIGRATION = "20261129110000_ScopedProductReadFloor"
FUTURE_SHEET = "Invented future declaration"
FUTURE_REVISION = "R8"


def docker(*args):
    """Run a local Docker operation with the existing sanitized test configuration."""
    return subprocess.check_output(["docker", *args], cwd=stack.ROOT, env=stack.ENV, text=True).strip()


def configure(cleanup):
    """Build the pinned predecessor and retain its uniquely named reference for pre-switch replay."""
    environment.configure()
    stack.ENV["UPLOAD_MAX_BYTES"] = "262144"
    cleanup(stack.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
    environment.BASE = V0
    environment.build_legacy()
    old = docker("image", "inspect", f"{stack.PROJECT}-api", "--format", "{{.Id}}")
    stack.compose("up", "--build", "-d", "--wait", "postgres")
    stack.compose("up", "--no-build", "--no-deps", "-d", "--wait", "api", "workbook-worker")
    stack.DocumentsAPI.ready()
    assert stack.sql("SELECT to_regclass('private_product_scopes') IS NULL;") == "t"
    return old


def select_api(image=None):
    """Start V1 from the current source, or replay a previously built exact API image; never touch the database volume."""
    if image is None:
        stack.compose("build", "api")
    else:
        docker("tag", image, f"{stack.PROJECT}-api:latest")
    stack.compose("up", "--no-build", "--no-deps", "--force-recreate", "-d", "--wait", "api")
    stack.DocumentsAPI.ready()
    return docker("image", "inspect", f"{stack.PROJECT}-api", "--format", "{{.Id}}")


def receipt_metadata(reader, receipt):
    """Read the actual persisted observation generation and immutable canonical fingerprint via the API."""
    return request(reader, f"/api/documents/{receipt}/observations")


def future_sources():
    """Generate another revision of the same printed product/line with an independent lot and declaration."""
    bom = book(((R1, (
        (f"{R1} Invented newer flange - Engineering BOM",), (f"Drawing SYN-R08 Rev {FUTURE_REVISION} | Status: Released",),
        FIELDS, (10, "SYN-FLANGE", "Other receipt and lot", 1, "EA", 120, 120, "Fictive Metals", "SYN-MET-1", "L-N"),
        ("Costs in CAD per unit",),
    )),))
    certificate = book(((FUTURE_SHEET, (
        DECLARATION, (R1, FUTURE_REVISION, 10, "SYN-FLANGE", "China", "Supplier Declaration",
                      "2026-01-01", "2099-12-31", "Fictive Metals", "SYN-MET-1", "L-N"),
    )),))
    return (("independent-revision.xlsx", XLSX, bom), ("independent-certificate.xlsx", XLSX, certificate))


def simulate_switch():
    """Model a future compatible schema only in this test database, without implementing or enabling V2 in the app."""
    stack.sql("ALTER TABLE private_product_lines DROP CONSTRAINT private_product_lines_product_key_line_key_key;")
    assert stack.sql("SELECT count(*) FROM pg_indexes WHERE indexname IN "
                     "('ux_product_line_legacy_key','ux_product_line_scoped_key','ux_product_line_scoped_row');") == "3"


def model_line(reader, template, reference, revision, lot):
    """Use real published workbook and approval citations to model a synthetic scoped baseline record."""
    receipt = reference["documentId"]
    row = exact_row(reader, receipt, R1, 4)
    meta = receipt_metadata(reader, receipt)
    scope, line, op = [str(uuid4()) for _ in range(3)]
    identity = template["identity"] | {"lotId": lot}
    payload = template | {"id": line, "operationId": op, "source": reference, "identity": identity}
    citation = {"documentId": receipt, "sheet": R1, "cells": ["A1", "A2"]}
    stack.sql(f"""
        INSERT INTO private_product_scopes
          (id, bom_document_id, projection_version, scope_key, product_key, revision, source_fingerprint, citation)
        VALUES ('{scope}', '{receipt}', {meta["projectionVersion"]}, '{R1}', '{R1}', '{revision}',
          '{meta["sourceFingerprint"]}', $cite${json.dumps(citation)}$cite$::jsonb);
        INSERT INTO private_product_lines
          (id, product_key, line_key, actor_id, operation_id, source_document_id, payload, request_hash, scope_id, scope_row_key)
        VALUES ('{line}', '{R1}', '10', '{template["actorId"]}', '{op}', '{receipt}',
          $payload${json.dumps(payload)}$payload$::jsonb, repeat('1', 64), '{scope}', $row${row["rowKey"]}$row$);
        """)
    return line, scope


def model_link(line, template, reference):
    """Model one future scoped link with a complete actual reviewed declaration in the disposable fixture only."""
    receipt = reference["documentId"]
    link, op = str(uuid4()), str(uuid4())
    payload = template | {"id": link, "operationId": op, "source": reference,
                          "location": {"sheet": FUTURE_SHEET, "headerRow": 1, "firstColumn": 1, "row": 2}}
    stack.sql(f"""
        INSERT INTO private_product_links
          (id, line_id, source_document_id, source_hash, row_key, actor_id, operation_id, payload, request_hash)
        SELECT '{link}', '{line}', document."Id", document."Sha256", repeat('2', 64),
          '{template["actorId"]}', '{op}', $payload${json.dumps(payload)}$payload$::jsonb, repeat('3', 64)
        FROM document_jobs document WHERE document."Id" = '{receipt}';
        """)
    return link


def unchanged_legacy(line):
    """Digest old payloads and review events as exact PostgreSQL bytes independent of new scope columns."""
    return stack.sql(f"""
        SELECT encode(sha256(convert_to(jsonb_build_array(
            (SELECT payload FROM private_product_lines WHERE id = '{line}'),
            (SELECT jsonb_agg(payload ORDER BY id) FROM private_product_links WHERE line_id = '{line}'),
            (SELECT jsonb_agg(payload ORDER BY field,version) FROM private_product_reliance WHERE line_id = '{line}'),
            (SELECT jsonb_agg(to_jsonb(s) ORDER BY "DocumentId","AssertionId") FROM candidate_review_sources s),
            (SELECT jsonb_agg(to_jsonb(d) ORDER BY "DocumentId","AssertionId","Version") FROM candidate_review_decisions d)
        )::text, 'UTF8')), 'hex');
        """)


def retain_floor(image):
    """Keep the tested API image only when explicitly requested and store a non-secret local manifest."""
    if os.getenv("SPURS_RETAIN_SCOPE_FLOOR") != "1":
        return
    tag = f"spurs-origin-vault-floor:{stack.PROJECT}"
    docker("tag", image, tag)
    source = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=stack.ROOT, text=True).strip()
    changed = subprocess.check_output(
        ["git", "ls-files", "-mo", "--exclude-standard"], cwd=stack.ROOT, text=True).splitlines()
    manifest = {"image": image, "tag": tag, "sourceBase": source, "migration": FLOOR_MIGRATION,
                "sourceFiles": {name: sha256((stack.ROOT / name).read_bytes()).hexdigest()
                                for name in sorted(set(changed))}}
    artifact = Path(stack.ROOT) / ".local/scope-floor-image.json"
    artifact.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"Retained disposable-workspace floor reference {tag} ({image})", flush=True)
