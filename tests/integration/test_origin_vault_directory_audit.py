"""Revision-bound S2 API evidence checks for B–D; not browser or release acceptance."""
import unittest

from origin_vault_directory_cases import (
    BOM, BOUNDARIES, CERTIFICATE_SHEET, COLLECTIONS, DECLARATION_BOOK, MATERIALS, PARTIAL, R1, R2, SCAN,
    applicability, authority_counts, cited, directory, exact_row, expected_as_of, explicit_confirmed_link,
    field, import_many_materials, import_near_matches, observation, read_pages, reader_account, request,
    resume_tabular_worker, start_workspace, unread_examples,
)


class OriginVaultDirectoryAudit(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Admit exactly the pre-authored synthetic S0 fixtures into the real isolated workspace."""
        cls.admin, cls.reader, cls.docs = start_workspace(cls.addClassCleanup)

    def page(self, name, **params):
        """Read the named directory with the independent authenticated reader."""
        return request(self.reader, directory(name, **params))

    def all(self, name, **params):
        """Read the whole named collection as explicit, bounded pages."""
        return read_pages(self.reader, directory(name), **params)

    def test_b_discovery_and_exact_located_partial(self):
        """Find a BOM and a certificate without preselected receipt ID; expose unresolved source cells."""
        docs = self.all("documents", limit=2, sort="newest")
        self.assertEqual(len(docs), len(self.docs))
        self.assertEqual({x["documentId"] for x in docs}, set(self.docs.values()))
        by_id = {x["documentId"]: x for x in docs}
        bom, cert, partial, scan = (by_id[self.docs[k]] for k in (BOM, DECLARATION_BOOK, PARTIAL, SCAN))
        self.assertEqual((bom["kind"], cert["kind"]), ("bill_of_materials", "supplier_declaration"))
        self.assertEqual((bom["status"], cert["status"], partial["status"], scan["status"]),
                         ("available", "available", "partial", "partial"))
        self.assertTrue(bom["label"] and cert["label"])
        self.assertNotIn(".xlsx", (bom["label"] + cert["label"]).casefold())
        located = exact_row(self.reader, partial["documentId"], "Nomenclature", 2)
        self.assertTrue(located["issues"])
        price = field(located, "extendedCost")
        self.assertEqual((price["literal"], price["normalized"], price["status"]), ("689,80", None, "unresolved"))
        self.assertTrue(cited(price, "Nomenclature", "G2", "689,80"))
        exact = request(self.reader, observation(partial["documentId"], rowKey=located["rowKey"]))
        self.assertEqual((exact["status"], exact["items"], exact["nextCursor"]), ("partial", [located], None))
        results = self.all("results", documentId=partial["documentId"], limit=2)
        self.assertTrue(any(x["rowKey"] == located["rowKey"] for x in results))
        exceptions = self.all("exceptions", documentId=partial["documentId"], limit=2)
        self.assertTrue(any(x["rowKey"] == located["rowKey"] and x["issues"] for x in exceptions))
        self.assertEqual(self.page("exceptions", documentId=bom["documentId"])["items"], [])

    def test_c_global_search_paging_scope_and_citations(self):
        """Verify all seven BOM inputs across pages, including a match absent from its first page."""
        doc = self.docs[BOM]
        scope = dict(documentId=doc, scopeKey=R1)
        first = self.page("materials", **scope, limit=2, sort="name")
        self.assertTrue(first["nextCursor"])
        self.assertNotIn("SYN-SPACER", {field(r, "partId")["normalized"] for r in first["items"]})
        material = self.all("materials", **scope, limit=2, sort="name")
        self.assertEqual({r["locator"]["row"]: field(r, "partId")["normalized"] for r in material}, MATERIALS[R1])
        self.assertEqual(len({r["rowKey"] for r in material}), 7)
        self.assertTrue(all((r["documentId"], r["scopeKey"], r["locator"]["sheet"]) == (doc, R1, R1) for r in material))
        self.assertEqual([field(r, "partId")["normalized"] for r in material], sorted(MATERIALS[R1].values()))
        desc = self.all("materials", **scope, limit=3, sort="name-desc")
        self.assertEqual([r["rowKey"] for r in desc], [r["rowKey"] for r in reversed(material)])
        hit, = self.page("materials", **scope, limit=2, q="syn-spacer")["items"]
        self.assertTrue(cited(field(hit, "partId"), R1, "B10", "SYN-SPACER"))
        self.assertEqual(self.page("materials", **scope, q="%")["items"], [])
        self.assertEqual(self.page("materials", documentId=doc, scopeKey="No such product")["items"], [])
        request(self.reader, directory("materials", **scope, limit=2, q="SYN-SPACER", sort="name",
                                       cursor=first["nextCursor"]), status=400)
        request(self.reader, directory("materials", **scope, limit=2, sort="name-desc", cursor=first["nextCursor"]), status=400)
        request(self.reader, directory("materials", scopeKey=R1), status=400)
        products = self.all("products", documentId=doc, limit=1)
        self.assertCountEqual([(x["scopeKey"], field(x, "revision")["normalized"]) for x in products],
                              [(R1, "R1"), (R2, "R2")])
        other, = self.page("materials", documentId=doc, scopeKey=R2)["items"]
        self.assertEqual(field(other, "partId")["normalized"], "SYN-FLANGE")
        self.assertTrue(cited(field(other, "partId"), R2, "B4", "SYN-FLANGE"))

    def test_d_no_supplier_name_merge_or_false_certificate_scope(self):
        """Keep both printed supplier IDs and only genuinely typed certificate rows."""
        supplier_rows = self.all("suppliers", documentId=self.docs[BOM], q="fictive metals", limit=2)
        ids = {field(r, "supplierId")["normalized"] for r in supplier_rows}
        self.assertEqual(ids, {"SYN-MET-1", "SYN-MET-2"})
        self.assertTrue(all(field(r, "supplier")["literal"] == "Fictive Metals" for r in supplier_rows))
        cert = self.all("certificates", documentId=self.docs[DECLARATION_BOOK], limit=1)
        self.assertCountEqual([(x["locator"]["row"], field(x, "productId")["normalized"],
                                field(x, "revision")["normalized"]) for x in cert], [(2, R1, "R1"), (3, R2, "R2")])
        self.assertEqual(len({r["rowKey"] for r in cert}), 2)
        self.assertEqual(self.page("certificates", documentId=self.docs[SCAN])["items"], [])

    def test_private_reader_and_revoked_cookie(self):
        """Protect all new directory routes and exact document-row read paths from anonymous/revoked sessions."""
        user, temporary = reader_account(self.admin)
        doc = self.docs[DECLARATION_BOOK]
        declared = exact_row(temporary, doc, CERTIFICATE_SHEET, 2)
        paths = [directory(c, limit=2) for c in COLLECTIONS] + [
            observation(doc, rowKey=declared["rowKey"]), applicability(doc, declared["rowKey"])
        ]
        for path in paths:
            with self.subTest(path=path.split("?")[0]):
                request(temporary, path)
                request(None, path, status=401)
        request(self.admin, f'/api/users/{user["id"]}', {"active": False}, method="PATCH")
        for path in paths:
            with self.subTest(revoked=path.split("?")[0]):
                request(temporary, path, status=401)

    def test_status_pending_failed_and_empty_are_distinct(self):
        """Do not render no current rows as success for actual pending or failed synthetic readings."""
        self.addCleanup(resume_tabular_worker)
        failed, queued = unread_examples(self.reader)
        for doc, reading, status in ((failed, "Failed", "unavailable"), (queued, "Queued", "awaiting_reading")):
            with self.subTest(reading=reading):
                item, = self.page("documents", documentId=doc)["items"]
                self.assertEqual((item["readingState"], item["status"]), (reading, status))
                result = request(self.reader, observation(doc))
                self.assertEqual((result["readingState"], result["status"], result["items"], result["nextCursor"]),
                                 (reading, status, [], None))
        self.assertEqual(self.page("documents", q="SYN-PHANTOM-DOC")["items"], [])

    def test_z_applicability_exact_scope_and_explicit_bidirectional_use(self):
        """Check suggestions against original citations and expose only one deliberately linked use in both directions."""
        bom, cert = self.docs[BOM], self.docs[DECLARATION_BOOK]
        source = exact_row(self.reader, cert, CERTIFICATE_SHEET, 2)
        target = exact_row(self.reader, bom, R1, 4)
        source_url, target_url = applicability(cert, source["rowKey"]), applicability(bom, target["rowKey"])
        self.assertEqual(authority_counts(), "0/0/0/0")
        before = request(self.reader, source_url)
        expected_as_of(before)
        self.assertEqual(before["recordedUses"], [])
        self.assertFalse(before["truncated"])
        self.assertEqual((before["source"]["documentId"], before["source"]["rowKey"]), (cert, source["rowKey"]))
        self.assertRegex(before["source"]["sourceFingerprint"], r"^[0-9a-f]{64}$")
        matches = [x for x in before["suggestions"] if x["state"] == "candidate"]
        match, = matches
        self.assertEqual((match["target"]["documentId"], match["target"]["rowKey"]), (bom, target["rowKey"]))
        checks = {check["field"]: check for check in match["checks"]}
        self.assertTrue(cited({"evidence": checks["partId"]["source"]}, CERTIFICATE_SHEET, "D2", "SYN-FLANGE"))
        self.assertTrue(cited({"evidence": checks["partId"]["target"]}, R1, "B4", "SYN-FLANGE"))
        expired_doc = self.docs[PARTIAL]
        expired = exact_row(self.reader, expired_doc, "Assertions", 2)
        expired_view = request(self.reader, applicability(expired_doc, expired["rowKey"]))
        restricted, = [x for x in expired_view["suggestions"] if x["target"]["rowKey"] == target["rowKey"]]
        self.assertEqual(restricted["state"], "restricted")
        self.assertTrue(any("expir" in reason.lower() for reason in restricted["reasons"]))
        self.assertEqual(expired_view["recordedUses"], [])

        def after_review():
            """Confirm that field approvals without a link don't create a recorded use on either side."""
            self.assertEqual(request(self.reader, source_url)["recordedUses"], [])
            self.assertEqual(request(self.reader, target_url)["recordedUses"], [])

        line, link, versions = explicit_confirmed_link(self.admin, self.reader, self.docs, after_review)
        for url, reverse in ((source_url, target), (target_url, source)):
            use, = request(self.reader, url)["recordedUses"]
            self.assertEqual((use["lineId"], use["linkId"], use["state"], use["target"]["rowKey"]),
                             (line, link, "usable", reverse["rowKey"]))
            self.assertEqual({(v["assertionId"], v["version"]) for v in use["sourceAssertions"]},
                             {(v["assertionId"], v["version"]) for v in versions})
        self.assertTrue(authority_counts().endswith("/1/1/0"))

        near = import_near_matches(self.reader)
        for number, rationale in ((2, "revision"), (3, "lot"), (4, "supplier")):
            with self.subTest(known_mismatch=rationale):
                row = exact_row(self.reader, near, BOUNDARIES, number)
                view = request(self.reader, applicability(near, row["rowKey"]))
                self.assertFalse(view["recordedUses"])
                self.assertTrue(all(s["state"] == "restricted" for s in view["suggestions"]))
                self.assertTrue(all(s["reasons"] for s in view["suggestions"]))
        undated = exact_row(self.reader, near, BOUNDARIES, 5)
        hold, = [s for s in request(self.reader, applicability(near, undated["rowKey"]))["suggestions"]
                 if s["target"]["rowKey"] == target["rowKey"]]
        self.assertEqual(hold["state"], "restricted")
        name_only = exact_row(self.reader, near, BOUNDARIES, 6)
        unconfirmed = request(self.reader, applicability(near, name_only["rowKey"]))
        self.assertEqual((unconfirmed["recordedUses"], unconfirmed["suggestions"]), ([], []))

        # Only after the small, exact check, add a deliberately over-limit set. Reads must not create uses.
        many = import_many_materials(self.reader)
        limited = request(self.reader, source_url)
        self.assertTrue(limited["truncated"])
        self.assertEqual(len(limited["suggestions"]), 20)
        self.assertGreater(len([s for s in limited["suggestions"] if s["target"]["documentId"] == many]), 0)
        self.assertTrue(all(s["state"] != "candidate" for s in limited["suggestions"]))
        self.assertEqual([item["linkId"] for item in limited["recordedUses"]], [link])


if __name__ == "__main__":
    unittest.main(verbosity=2)
