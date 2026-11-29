"""Check the server's OCR interpretation independently of provider accuracy, on an isolated PostgreSQL."""
import json
import unittest
import uuid

from document_fixtures import form
from printed_fixtures import pdf
from product_proof_fixture import login, workspace
from workspace_client import REQUEST_HEADER, api_json, call


class ProductTables(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start the synthetic loopback workspace, never a real reader, database or provider."""
        cls.base, compose = workspace(cls.addClassCleanup)
        cls.compose = staticmethod(compose)

    def test_scoped_ocr_declaration_and_tables(self):
        """Accept a synthetic declaration header; its support must not transfer to another physical page."""
        self.exercise_period("Supplier declaration", "supplier_declaration", "PROD-8")

    def test_certificate_missing_start_cannot_authorize_origin(self):
        """A reviewed end date alone does not make an origin certificate current."""
        self.exercise_period("Certificate of origin", "origin_certificate", "PROD-9")

    def exercise_period(self, title, document_type, product):
        """Check document_type and its local scope for the supplied synthetic title and product."""
        admin = login(self.base)
        header = "Product | Line | Part | Lot | Supplier ID | Country of origin | HS code"
        lines = [[title, "Valid until: 2099-04-30", header,
                  f"{product} | LN-1 | PART-1 | LOT-2 | SUP-3 | Canada | 7318.15"],
                 [header, f"{product} | LN-2 | PART-2 | LOT-3 | SUP-3 | Mexico | 7326.90"]]
        data, typ = form([("file", "synthetic-tables.pdf", "application/pdf", pdf(2, lines))])
        status, _, received = call(self.base, "/api/documents", data, {
            "Cookie": admin, **REQUEST_HEADER, "Content-Type": typ, "Idempotency-Key": str(uuid.uuid4())})
        self.assertEqual(status, 202)
        doc = str(uuid.UUID(received["id"]))
        result = dict(documentId=doc, version="1", readerVersion="spur/1:offline-product-proof",
                      fragments=[dict(method="ocr", locator=dict(kind="page", page=n), text="\n".join(ls))
                                 for n, ls in enumerate(lines, 1)], warnings=[])
        # Inject only the reader boundary, by receipt, inside this test's random Compose project.
        # Hex encoding makes the fixed synthetic JSON a SQL value, never SQL syntax.
        encoded = json.dumps(result).encode().hex()
        sql = (f"""UPDATE document_jobs SET "State"='Completed', "Attempt"=1, """
               f""""ResultJson"=convert_from(decode('{encoded}','hex'),'UTF8')::jsonb WHERE "Id"='{doc}'""")
        self.compose("exec", "-T", "postgres", "psql", "-v", "ON_ERROR_STOP=1", "-U", "documents",
                     "-d", "documents", "-c", sql)

        def req(path, data=None):
            """Call an authenticated product or review endpoint and require a successful result."""
            status, _, body = api_json(self.base, path, data=data, cookie=admin)
            self.assertEqual(status, 200, (path, body))
            return body

        route = "/api/documents/" + doc
        self.assertEqual(result, req(route + "/result"))
        items = req(route + "/reviews")["items"]
        for item in items:
            req(route + "/reviews/" + item["assertionId"] + "/decisions",
                dict(operationId=str(uuid.uuid4()), expectedVersion=0, action="accept"))
        meta = {i["source"]["field"]: i["source"]["normalizedValue"] for i in items if "rowContext" not in i["source"]}
        self.assertEqual(meta, {"documentType": document_type, "validTo": "2099-04-30"})
        for page, part, lot, country in [(1, "PART-1", "LOT-2", "CA"), (2, "PART-2", "LOT-3", "MX")]:
            row = [i for i in items if i["source"].get("rowContext", {}).get("page") == page]
            self.assertEqual(len(row), 7)
            for i in row:
                cites = i["source"]["evidence"]
                self.assertEqual([c["excerpt"] for c in cites], [lines[page-1][-1], header])
                self.assertTrue(all(c["locator"] == {"kind": "page", "page": page} for c in cites))
            line = req("/api/product-lines", dict(operationId=str(uuid.uuid4()), reason="Synthetic reference",
                       identity=dict(productId=product, lineId=f"LN-{page}", partId=part, lotId=lot, supplierId="SUP-3")))
            path = "/api/product-lines/" + line["id"]
            detail = req(path + "/links", dict(operationId=str(uuid.uuid4()), reason="Exact synthetic row",
                         source=dict(documentId=doc, assertions=[dict(assertionId=i["assertionId"], version=1) for i in row])))
            comparison = next(c for c in detail["comparisons"] if c["field"] == "declaredOrigin")
            claim, = comparison["sources"]
            eligible = page == 1 and document_type == "supplier_declaration"
            self.assertEqual((claim["value"], claim["eligibleForReliance"]), (country, eligible))
            if not eligible:
                self.assertIsNotNone(claim["restriction"])
        self.assertEqual(result, req(route + "/result"))


if __name__ == "__main__":
    unittest.main()
