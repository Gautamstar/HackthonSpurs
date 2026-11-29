"""Real isolated PostgreSQL controls and independent native evidence for tracker pointers."""
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
import subprocess
from uuid import UUID

from observation_test_environment import configure, terminal_run, wait_for
from origin_vault_baseline import admit
from origin_vault_directory_cases import R1, endpoint, observation, reader_account, request, stack
from origin_vault_fixtures import FIELDS, XLSX, book


def launch():
    """Start only disposable local API/native worker services with an inventoried private reader."""
    configure()
    stack.ENV["UPLOAD_MAX_BYTES"] = "262144"
    stack.compose("up", "--build", "-d", "--wait", "--wait-timeout", "180", "postgres", "api", "workbook-worker")
    stack.DocumentsAPI.ready()
    admin = stack.DocumentsAPI.cookie
    return admin, reader_account(admin)[1]


def upload(reader, name, body):
    """Admit a synthetic native workbook and wait for its actual business publication."""
    receipt = str(UUID(admit(name, XLSX, body, reader)))
    wait_for(lambda: terminal_run(receipt))
    return receipt


def track(reader, receipt, product=R1, revision="R1"):
    """Read only one private selected native revision."""
    return request(reader, endpoint("/api/product-lines/tracker", productKey=product,
                                    revision=revision, bomReceiptId=receipt))


def expected_row(reader, pointer, status=200):
    """Reopen the advertised exact receipt/row using both independent publication pins."""
    return request(reader, observation(pointer["documentId"], rowKey=pointer["rowKey"],
                                       projectionVersion=pointer["projectionVersion"],
                                       sourceFingerprint=pointer["sourceFingerprint"]), status=status)


def workbook_variant(revision, amounts, *, split=False, dates=()):
    """Form one synthetic exact BOM, optionally next to a separate headed band with reused part."""
    tail = (None, "Input P/N", "Qty", "UoM") if split else ()
    peer = (None, "PX-REUSED", 777, "kg") if split else ()
    rows = [(f"{R1} Invented navigation - Engineering BOM",), (f"Drawing SYN-PIN Rev {revision} | Status: Released",),
            FIELDS + tail]
    rows += [(10 + i * 10, "PX-REUSED" if i == 0 else "PX-OTHER", "Invented input", 1, "EA", 5, amount,
              "Fictive name", "SYN-FICT", "LOT-T") + peer for i, amount in enumerate(amounts)]
    rows += [("Costs in CAD per unit",)] + [(date,) for date in dates]
    return book(((R1, tuple(rows)),))


def duplicate_row(receipt, pointer):
    """Inject an exact duplicate projection in fixture SQL to prove row ambiguity fails closed."""
    key = pointer["rowKey"].replace("'", "''")
    version = int(pointer["projectionVersion"])
    stack.sql(f"""
        INSERT INTO document_observation_rows
          (document_id,projection_version,row_key,ordinal,kind,scope_key,label,locator,issues)
        SELECT document_id,projection_version,'fixture/exact-duplicate',
               (SELECT max(ordinal)+1 FROM document_observation_rows WHERE document_id='{receipt}' AND projection_version={version}),
               kind,scope_key,label,locator,issues
        FROM document_observation_rows WHERE document_id='{receipt}' AND projection_version={version} AND row_key='{key}';
        INSERT INTO document_observation_fields
          (document_id,projection_version,row_key,ordinal,field_name,literal,normalized,unit,source_status,evidence)
        SELECT document_id,projection_version,'fixture/exact-duplicate',ordinal,field_name,literal,normalized,unit,source_status,evidence
        FROM document_observation_fields WHERE document_id='{receipt}' AND projection_version={version} AND row_key='{key}';
        """)


@contextmanager
def lock_rows():
    """Pin a real concurrent transaction; release the fixture lock even if an assertion fails."""
    args = ["docker", "compose", "--env-file", stack.ENV_FILE, "-p", stack.PROJECT, "exec", "-T", "postgres",
            "psql", "-XAtq", "-v", "ON_ERROR_STOP=1", "-U", "documents", "-d", "documents"]
    with subprocess.Popen(args, cwd=stack.ROOT, env=stack.ENV, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                          encoding="utf-8", bufsize=1) as psql:
        try:
            send(psql, "BEGIN; LOCK TABLE document_observation_rows IN ACCESS EXCLUSIVE MODE; SELECT 'synthetic-ready';")
            assert psql.stdout.readline().strip() == "synthetic-ready"
            yield psql
        finally:
            if psql.poll() is None:
                try:
                    send(psql, "ROLLBACK;")
                    psql.stdin.close()
                    psql.wait(timeout=8)
                except (BrokenPipeError, subprocess.TimeoutExpired):
                    if psql.poll() is None:
                        psql.terminate()
                        psql.wait(timeout=8)


def send(psql, statement):
    """Send one fixture-only statement and flush it without a shell."""
    psql.stdin.write(statement + "\n")
    psql.stdin.flush()


def during_snapshot(reader, receipt, revision):
    """Wait for the tracker SQL to block after reading the native source, then change the run marker before it resumes."""
    with ThreadPoolExecutor(max_workers=1) as pool:
        with lock_rows() as psql:
            running = pool.submit(track, reader, receipt, R1, revision)
            wait_for(lambda: stack.sql(
                "SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE wait_event_type='Lock' "
                "AND query LIKE '%WITH publication AS MATERIALIZED%');") == "t", seconds=5)
            send(psql, f"UPDATE document_observation_runs SET source_fingerprint=repeat('0',64) "
                       f"WHERE document_id='{receipt}' AND projection_version=1; COMMIT; SELECT 'synthetic-committed';")
            assert psql.stdout.readline().strip() == "synthetic-committed"
            return running.result(timeout=10)
