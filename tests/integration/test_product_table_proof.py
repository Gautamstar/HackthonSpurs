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

    def test_labeled_certification_after_issuer_cannot_authorize_hs(self):
        """An alternate explicit certificate label after its issuer still requires reviewed coverage."""
        self.exercise_period("Synthetic issuer\nDocument type: Certification of Origin", "origin_certificate", "PROD-10")

    def test_draft_with_reviewed_dates_is_not_an_issued_certificate(self):
        """A draft with a complete current period must not be promoted or relied on as an issued certificate."""
        self.exercise_period("Document type: Draft Certification of Origin", None, "PROD-11", start="2020-01-01")

    def test_manual_hs_reference_is_not_documentary_proof(self):
        """Try to rely on an uncited manual reference and check a fresh reader sees no decision."""
        admin = login(self.base)
        field = "suggestedHs"
        status, _, line = api_json(self.base, "/api/product-lines", cookie=admin, data=dict(
            operationId=str(uuid.uuid4()), reason="Synthetic manual reference",
            identity=dict(productId="MANUAL-P", lineId="LN-M", partId="PART-M"),
            values=[dict(field=field, value="9910.01")]))
        self.assertEqual(status, 200, line)
        path = "/api/product-lines/" + line["id"]
        status, _, detail = api_json(self.base, path, cookie=admin)
        self.assertEqual(status, 200)
        hs = next(c for c in detail["comparisons"] if c["field"] == field)
        self.assertEqual((hs["status"], hs["sources"]), ("insufficient", []))
        self.assertIsNone(hs["baseline"].get("assertionId"))
        self.assertFalse(hs["baselineEligibleForReliance"])
        status, _, error = api_json(self.base, path + "/reliance", cookie=admin, data=dict(
            operationId=str(uuid.uuid4()), expectedVersion=0, field=field, revision=hs["revision"],
            action="keep_baseline", reason="Synthetic negative control"))
        self.assertEqual((status, error.get("code")), (409, "product_reliance_unavailable"))
        status, _, history = api_json(self.base, path + "/history?field=" + field, cookie=login(self.base, reader=True))
        self.assertEqual((status, history), (200, []))

    def exercise_period(self, title, document_type, product, start=None):
        """Check the expected type, optional coverage start and row scope for a synthetic title and product."""
        admin = login(self.base)
        header = "Product | Line | Part | Lot | Supplier ID | Country of origin | HS code"
        period = ([f"Valid from: {start}"] if start else []) + ["Valid until: 2099-04-30"]
        lines = [[*title.splitlines(), *period, header,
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
            if item["source"]["field"] == "documentType" and document_type is None:
                self.assertIsNone(item["source"].get("normalizedValue"))
                continue
            req(route + "/reviews/" + item["assertionId"] + "/decisions",
                dict(operationId=str(uuid.uuid4()), expectedVersion=0, action="accept"))
        meta = {i["source"]["field"]: i["source"].get("normalizedValue") for i in items if "rowContext" not in i["source"]}
        expected_meta = {"documentType": document_type, "validTo": "2099-04-30"}
        if start:
            expected_meta["validFrom"] = start
        self.assertEqual(meta, expected_meta)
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
            if document_type != "supplier_declaration":
                hs = next(c for c in detail["comparisons"] if c["field"] == "suggestedHs")
                claim, = hs["sources"]
                self.assertFalse(claim["eligibleForReliance"])
                status, _, error = api_json(self.base, path + "/reliance", cookie=admin, data=dict(
                    operationId=str(uuid.uuid4()), expectedVersion=0, field=hs["field"], revision=hs["revision"],
                    action="rely_on_source", assertionId=claim["assertionId"], reason="Ineligible certificate control"))
                self.assertEqual((status, error.get("code")), (409, "product_reliance_unavailable"))
        self.assertEqual(result, req(route + "/result"))


if __name__ == "__main__":
    unittest.main()
