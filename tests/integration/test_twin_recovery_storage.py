"""Prove the recovery harness itself preserves the same populated DB and four private originals in two new clones."""
from contextlib import ExitStack
from hashlib import sha256
from pathlib import Path
import tempfile
import unittest
from urllib.request import Request, urlopen

from explicit_scoped_proof_cases import check_coverage, check_uses, import_inputs
from explicit_scoped_proof_stack import start
from origin_vault_directory_cases import explicit_confirmed_link, request, stack
from twin_recovery_fixture import LANES, archive_ids, freeze_twins, run_clone_api
from twin_recovery_state import assert_originals, business_state, database_state


def downloaded_objects(reader, inventory):
    """Open every exact restored receipt over authenticated loopback HTTP and compare length, attachment and bytes."""
    import uuid
    if not stack.DocumentsAPI.base.startswith("http://127.0.0.1:"):
        raise ValueError("Expected a local private runtime.")
    for name, (size, expected) in inventory.items():
        receipt = str(uuid.UUID(hex=name.removesuffix(".original")))
        action = Request(stack.DocumentsAPI.base + f"/api/documents/{receipt}/original", headers={"Cookie": reader})
        with urlopen(action, timeout=10) as result:
            data = result.read()
            if not (result.status == 200 and "attachment" in result.headers.get("Content-Disposition", "") and
                    "no-store" in result.headers.get("Cache-Control", "") and len(data) == size and
                    sha256(data).hexdigest() == expected):
                raise AssertionError("HTTP response did not return the exact private original.")


class TwinRecoveryStorage(unittest.TestCase):
    """Test the twin-clone substrate using the same writer as a control, not as a substitute for either floor."""

    def test_exact_twins_with_writer_control(self):
        """Keep identical receipts, reviewed values, links, scope pointers and private objects across both fresh clones."""
        with ExitStack() as done:
            local = Path(stack.ROOT, ".local")
            local.mkdir(exist_ok=True)
            directory = done.enter_context(tempfile.TemporaryDirectory(prefix="twins-", dir=local))
            writer = start(done.callback, directory)
            reader, docs, (old, source, other, _) = import_inputs(stack.DocumentsAPI.cookie)
            line_id, link_id, _ = explicit_confirmed_link(stack.DocumentsAPI.cookie, reader, docs, lambda: None)
            check_coverage(reader, old, other, 68.98, 0)
            check_uses(reader, old, source, {link_id: "usable"})
            utility, db, files, pins = freeze_twins(done.callback)
            self.assertEqual(len(files), 4)
            for key in ("private_product_lines", "private_product_links", "candidate_review_decisions",
                        "candidate_review_sources", "document_observation_fields", "__EFMigrationsHistory"):
                self.assertGreater(db[key][0], 0, key)
            for lane in LANES:
                run_clone_api(lane, writer)
                self.assertEqual(request(reader, f"/api/product-lines/{line_id}")["line"]["id"], line_id)
                request(None, f"/api/product-lines/{line_id}", status=401)
                request(reader, "/api/product-lines", {}, status=403)
                check_coverage(reader, old, other, 68.98, 0)
                check_uses(reader, old, source, {link_id: "usable"})
                downloaded_objects(reader, files)
                self.assertEqual(business_state(database_state(lane)), business_state(db))
                self.assertEqual(assert_originals(lane, utility), files)
            self.assertEqual(archive_ids(utility), pins)
            self.assertEqual(database_state("source"), db)
            self.assertEqual(assert_originals("source", utility), files)
            print(f"TWIN CONTROL: {len(db)} DB tables, {len(files)} originals, two restored pairs,"
                  f" identical writer={writer}, dump={pins[0]}, objectArchive={pins[1]}; no floor exercised.")


if __name__ == "__main__":
    unittest.main(verbosity=2)
