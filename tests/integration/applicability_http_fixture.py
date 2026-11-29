"""Publish private synthetic receipts and resolve their exact physical rows for HTTP applicability checks."""
import uuid
from urllib.parse import urlencode

from observation_test_environment import wait_for, wait_for_reading
from origin_vault_baseline import upload
from origin_vault_fixtures import XLSX
import test_document_api as stack


def received(name, source, media=XLSX):
    """Publish exact synthetic bytes through the local Worker and wait for the persisted projection."""
    status, _, payload = upload(stack.DocumentsAPI.cookie, name, media, source, str(uuid.uuid4()))
    assert status == 202, status
    receipt = str(uuid.UUID(payload["id"]))
    wait_for_reading(receipt)
    wait_for(lambda: stack.sql(f"""
        SELECT 1 FROM document_observation_runs WHERE document_id = '{receipt}' AND queue_state = 'terminal';
        """) == "1")
    return receipt


def observed_row(receipt, sheet, row):
    """Locate one selected physical row after projection; fixture offsets are independent of generated keys."""
    key = stack.sql(f"""
        SELECT row_key FROM document_observation_rows WHERE document_id = '{receipt}'
          AND locator->>'sheet' = '{sheet}' AND locator->>'row' = '{row}';
        """)
    assert key and "\n" not in key
    return key


def path(receipt, key, **args):
    """Build an exact URL with the row key encoded as a query parameter, preserving its slashes."""
    return f"/api/documents/{receipt}/applicability?" + urlencode({"rowKey": key, **args})
