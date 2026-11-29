"""Exercise private directory filtering and cursor semantics in a disposable real PostgreSQL workspace."""
import time
import unittest
from urllib.parse import urlencode

from origin_vault_baseline import admit, bootstrap_reader, request
from observation_test_environment import configure, stack
from origin_vault_fixtures import FIELDS, PRODUCT, XLSX, ambiguous_book, book, certificates, clean_bom
from printed_fixtures import pdf


def later_revision():
    """Provide one real workbook with the same printed product, scope and line but another revision."""
    return book(((PRODUCT, (
        (f"{PRODUCT} Alternate rotor - Engineering BOM",), ("Drawing SYN-R01 Rev R9 | Status: Released",),
        FIELDS, (10, "SYN-FLANGE", "Alternate flange", 2, "EA", 3, 6, "Fictive Metals", "SYN-MET-2", "L-R9"),
        ("Costs in CAD per unit",), ("Cost basis date: 2026-11-02",),
    )),))


class EvidenceDirectory(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start isolated API and workbook hosts, then submit known partial, pending and complete receipts."""
        configure()
        cls.addClassCleanup(stack.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
        stack.compose("up", "--build", "-d", "--wait", "--wait-timeout", "180", "api", "workbook-worker")
        stack.DocumentsAPI.ready()
        cls.reader = bootstrap_reader()
        cls.bom = admit("invented-scope.xlsx", XLSX, clean_bom(), cls.reader)
        cls.second = admit("same-names-other-receipt.xlsx", XLSX, later_revision(), cls.reader)
        cls.declaration = admit("supplement.xlsx", XLSX, certificates(), cls.reader)
        cls.ambiguous = admit("partial.xlsx", XLSX, ambiguous_book(), cls.reader)
        cls.queued = admit("private-name-not-retained.pdf", "application/pdf", pdf(1), cls.reader)
        cls.failed = admit("invented-failure.pdf", "application/pdf", pdf(1), cls.reader)
        stack.sql(f"""UPDATE document_jobs SET "State"='Failed', "FailureCode"='document_not_renderable'
                 WHERE "Id"='{cls.failed}'::uuid;""")
        for _ in range(120):
            if stack.sql("SELECT count(*) FROM document_observation_runs WHERE queue_state='terminal';") == "4":
                return
            time.sleep(.5)
        raise AssertionError("Four native workbook publications were not available in time.")

    def page(self, collection, **options):
        """Read one directory page for collection as authenticated reader, with exact filter options."""
        return request(self.reader, "/api/workspace/evidence/" + collection + "?" + urlencode(options))

    def all_pages(self, collection, **options):
        """Traverse at most twenty pages and fail on repeated physical identities or missing termination."""
        cursor = None
        items = []
        for _ in range(20):
            page = self.page(collection, **options, **({"cursor": cursor} if cursor is not None else {}))
            items.extend(page["items"])
            cursor = page["nextCursor"]
            if cursor is None:
                self.assertEqual(len(items), len({item["id"] for item in items}))
                return items
        self.fail("Directory cursor never terminated.")

    def test_distinct_document_kinds_pending_and_failure(self):
        """Keep the inventory complete and label only defensible business types, never original filenames."""
        documents = {item["documentId"]: item for item in self.all_pages("documents", limit=2)}
        self.assertEqual(len(documents), 6)
        pending = documents[self.queued]
        self.assertEqual((pending["readingState"], pending["status"], pending["kind"], pending["label"]),
                         ("Queued", "awaiting_reading", "document", None))
        self.assertEqual((documents[self.failed]["readingState"], documents[self.failed]["status"]), ("Failed", "unavailable"))
        self.assertEqual((documents[self.bom]["kind"], documents[self.bom]["scopeCount"]), ("bill_of_materials", 2))
        self.assertEqual(pending["scopeCount"], 0)
        self.assertEqual(documents[self.declaration]["kind"], "supplier_declaration")
        self.assertEqual((documents[self.declaration]["label"], documents[self.declaration]["scopeCount"]),
                         ("Supplier Declaration", 2))
        self.assertEqual([item["documentId"] for item in self.all_pages("documents", status="unavailable")], [self.failed])
        self.assertNotIn("private-name-not-retained", str(documents))

    def test_global_query_order_and_physical_provenance(self):
        """Apply fields to the full dataset, preserve repeated labels, and scope exact versions before paging."""
        matches = self.all_pages("materials", q="sYn-FlAnGe", sort="name-desc", limit=1)
        exact = [(row["documentId"], row["scopeKey"], row["locator"]["row"]) for row in matches]
        expected = {(self.bom, scope, 4) for scope in ("SYNTH-ROTOR-01", "SYNTH-ROTOR-02")}
        expected.add((self.second, "SYNTH-ROTOR-01", 4))
        self.assertEqual(set(exact), expected | {(self.ambiguous, None, 2)})
        self.assertEqual(len(exact), len(set(exact)))
        cited = next(row for row in matches if row["documentId"] == self.bom and row["scopeKey"] == "SYNTH-ROTOR-01")
        part, = [field for field in cited["fields"] if field["field"] == "partId"]
        self.assertEqual((cited["projectionVersion"], part["literal"]), (1, "SYN-FLANGE"))
        self.assertTrue(any(e["locator"]["range"] == "B4" for e in part["evidence"]))
        for sort in ("newest", "oldest", "name", "name-desc"):
            with self.subTest(sort=sort):
                options = {"documentId": self.bom, "scopeKey": "SYNTH-ROTOR-01", "sort": sort}
                tiny = self.all_pages("materials", limit=2, **options)
                self.assertEqual(tiny, self.page("materials", limit=50, **options)["items"])
                self.assertEqual(len(tiny), 7)
        self.assertEqual(self.page("materials", q="No matching literal", limit=1), {"items": [], "nextCursor": None})

    def test_product_supplier_certificate_exception_meanings(self):
        """Retain sibling scopes and repeated suppliers without making untyped claims into certificates."""
        scopes = self.all_pages("products", documentId=self.bom, limit=1)
        pairs = {tuple(next(field["normalized"] for field in row["fields"] if field["field"] == name)
                       for name in ("productId", "revision")) for row in scopes}
        self.assertEqual(pairs, {("SYNTH-ROTOR-01", "R1"), ("SYNTH-ROTOR-02", "R2")})
        reused = self.all_pages("products", q="synth-rotor-01", sort="name", limit=1)
        self.assertEqual({(row["documentId"], row["scopeKey"], next(field["normalized"] for field in row["fields"]
                          if field["field"] == "revision")) for row in reused},
                         {(self.bom, "SYNTH-ROTOR-01", "R1"), (self.second, "SYNTH-ROTOR-01", "R9")})
        suppliers = self.all_pages("suppliers", q="Fictive Metals", documentId=self.bom, limit=2)
        self.assertEqual(len(suppliers), 5)
        identity = {field["normalized"] for row in suppliers for field in row["fields"] if field["field"] == "supplierId"}
        self.assertEqual(identity, {"SYN-MET-1", "SYN-MET-2"})
        scopes = self.all_pages("certificates", documentId=self.declaration, limit=1)
        self.assertEqual(len(scopes), 2)
        self.assertTrue(all(row["kind"] == "supplier_declaration" and row["scopeKey"] for row in scopes))
        self.assertEqual(len(self.page("certificates", documentId=self.ambiguous)["items"]), 1)
        exceptions = self.all_pages("exceptions", limit=2)
        self.assertTrue(any(row["documentId"] == self.ambiguous and row["locator"] for row in exceptions))
        self.assertTrue(any(row["documentId"] == self.failed and row["locator"] is None for row in exceptions))
        self.assertFalse(any(row["documentId"] == self.bom for row in exceptions))

    def test_cursor_context_filters_and_read_only_access(self):
        """Reject changed selection and unauthorized access; a GET does not enqueue or approve work."""
        route = "/api/workspace/evidence/materials"
        request(None, route, status=401)
        snapshot_sql = "SELECT count(*),sum(attempt) FROM document_observation_runs;"
        before = stack.sql(snapshot_sql)
        options = {"documentId": self.bom, "kind": "material", "sort": "name", "q": "syn-"}
        first = self.page("materials", limit=1, **options)
        token = first["nextCursor"]
        self.assertEqual(len(first["items"]), 1)
        self.assertIsNotNone(token)
        self.assertEqual(len(self.page("materials", limit=3, cursor=token, **options)["items"]), 3)
        for override in ({"q": "different"}, {"sort": "newest"}, {"status": "available"},
                         {"kind": "supplier_mention"}, {"scopeKey": "SYNTH-ROTOR-01"}, {"documentId": self.second}):
            with self.subTest(override=override):
                params = options | override | {"cursor": token}
                failure = request(self.reader, route + "?" + urlencode(params), status=400)
                self.assertEqual(failure["code"], "invalid_evidence_directory_request")
        for malformed in ("?limit=51", "?q=a&q=b", "?scopeKey=alone", "?sort=unknown", "?cursor=bad"):
            request(self.reader, route + malformed, status=400)
        self.assertEqual(stack.sql(snapshot_sql), before)
        self.assertEqual(stack.sql("SELECT count(*) FROM candidate_review_decisions;"), "0")
        self.assertEqual(stack.sql("SELECT count(*) FROM private_product_links;"), "0")


if __name__ == "__main__":
    unittest.main(verbosity=2)
