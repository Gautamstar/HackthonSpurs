"""Check provider-free persisted business output, before any review or business GET, on the frozen S0 originals."""
import json
import time
import unittest
from uuid import UUID
from urllib.parse import urlencode

from origin_vault_baseline import admit, bootstrap_reader, configure, request, stack
from origin_vault_fixtures import XLSX, book, originals
from origin_vault_metrics import FIELD_NAMES, load_oracle, workbook_fields


class OriginVaultObservations(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start an isolated real database, API, and local reader processes; admit only invented originals."""
        configure()
        cls.addClassCleanup(stack.compose, "--profile", "local-pdf", "down", "-v", "--remove-orphans", "--rmi", "local")
        stack.compose("--profile", "local-pdf", "up", "--build", "-d", "--wait", "--wait-timeout", "180",
                      "api", "workbook-worker", "pdf-worker")
        stack.DocumentsAPI.ready()
        reader = bootstrap_reader()
        cls.reader = reader
        sources = originals()
        sources["adjacent.xlsx"] = (XLSX, book((("Blocks", (
            ("Part", "Qty", None, "Part", "Supplier", "Currency"),
            ("LEFT-PART", 2, None, "RIGHT-PART", "Separate supplier", "CAD"),
            ("Part", "Unit cost", None, "Unit", "Currency"),
            ("COST-PART", 15, None, "kg", "USD"),
        )),)))
        sources["position.csv"] = ("text/csv", b"Part,Qty,Unit\r\nSYN-ONE,,EA\r\nSYN-TWO,2,EA")
        sources["separated.csv"] = ("text/csv",
            b'Part,Qty,,Unit,Supplier\r\n"WIDE,PART",2,,kg,Separate vendor\r\nVALID-2,4,,EA,Another vendor')
        cls.docs = {name: str(UUID(admit(name, mime, data, reader))) for name, (mime, data) in sources.items()}
        cls.oracle = load_oracle()
        for _ in range(120):
            count = stack.sql("SELECT count(*) FROM document_observation_runs WHERE queue_state='terminal';")
            if count.strip() == str(len(cls.docs)):
                return
            time.sleep(.5)
        raise AssertionError("Expected one automatic terminal business projection per admitted source, without a GET.")

    def rows(self, name):
        """Read actual persisted row/field data from this test's private, disposable DB only."""
        doc = self.docs[name]
        sql = f"""SELECT coalesce(json_agg(r ORDER BY r.ordinal),'[]') FROM (
            SELECT r.ordinal,r.kind,r.scope_key,r.locator,r.issues,
                (SELECT json_agg(json_build_object('key',field_name,'literal',literal,'normalized',normalized,
                    'status',source_status,'evidence',evidence) ORDER BY ordinal)
                 FROM document_observation_fields f
                 WHERE (f.document_id,f.projection_version,f.row_key)=(r.document_id,r.projection_version,r.row_key)) fields
            FROM document_observation_rows r WHERE document_id='{doc}' AND projection_version=1) r;"""
        return json.loads(stack.sql(sql))

    def test_every_physical_workbook_field(self):
        """All 133 annotated values must have the correct meaning, normalization, receipt-local row and cell."""
        for name, doc in self.oracle["workbooks"].items():
            rows = self.rows(name)
            for sheet, oracle in doc["sheets"].items():
                for number, fields in workbook_fields(oracle):
                    with self.subTest(name=name, sheet=sheet, row=number):
                        row, = [r for r in rows if (r["locator"]["sheet"], r["locator"]["row"]) == (sheet, number)]
                        for coord, (key, literal, normalized) in fields.items():
                            field = FIELD_NAMES.get(key, key)
                            matches = [f for f in row["fields"] if f["key"] == field and f["literal"] == literal and
                                       any(e["excerpt"] == literal and e["locator"].get("range") == coord and
                                           e["locator"].get("sheet") == sheet for e in f["evidence"])]
                            self.assertEqual(len(matches), 1, (coord, field, literal))
                            self.assertEqual(matches[0]["normalized"], normalized, (coord, field))
            if doc["group"] == "clean":
                outcome = stack.sql(f"SELECT outcome FROM document_observation_runs WHERE document_id='{self.docs[name]}';")
                self.assertEqual(outcome.strip(), "available", name)

    def test_bom_scopes_and_uncertain_data(self):
        """Keep clean material rows tied to the right revisions and disclose missing French costs as exceptions."""
        rows = self.rows("invented-multi-bom.xlsx")
        materials = [r for r in rows if r["kind"] == "material"]
        for sheet, revision, expected in (("SYNTH-ROTOR-01", "R1", 7), ("SYNTH-ROTOR-02", "R2", 1)):
            scoped = [r for r in materials if r["scope_key"] == sheet]
            self.assertEqual(len(scoped), expected)
            for row in scoped:
                self.assertTrue(any(f["key"] == "revision" and f["normalized"] == revision for f in row["fields"]))
        ambiguous = self.rows("invented-ambiguous.xlsx")
        french = [r for r in ambiguous if r["locator"]["sheet"] == "Nomenclature" and r["kind"] == "material"]
        self.assertEqual([r["locator"]["row"] for r in french], [2, 4])
        self.assertTrue(all(row["issues"] for row in french))

    def test_scan_has_cited_rows_or_explicit_limits(self):
        """Require each table row's own words and page, no cross-row join, and a located limit on the cropped page."""
        rows = self.rows(self.oracle["pdf"]["source"])
        for annotated in self.oracle["pdf"]["rows"]:
            if annotated["kind"] != "table":
                continue
            matching = [r for r in rows if r["locator"]["page"] == annotated["page"] and
                        {f["literal"] for f in r["fields"]} >= set(annotated["literals"])]
            self.assertEqual(len(matching), 1, annotated["literals"])
            self.assertTrue(matching[0]["locator"].get("row") or matching[0]["locator"].get("line"))
        self.assertTrue(any(r["locator"]["page"] == 3 and r["issues"] for r in rows))
        self.assertFalse(any(r["kind"] == "declaration" for r in rows), "An origin mention is not a certificate.")

    def test_unavailable_value_belongs_to_the_lone_located_label(self):
        """Expose the exact Article label in list and pinned row reads, without changing immutable stored evidence."""
        name = self.oracle["pdf"]["source"]
        path = f"/api/documents/{self.docs[name]}/observations"
        persisted = self.rows(name)
        page = request(self.reader, path + "?limit=25")
        items = list(page["items"])
        cursor = page["nextCursor"]
        while cursor is not None:
            more = request(self.reader, path + "?" + urlencode({"cursor": cursor, "limit": 25}))
            items.extend(more["items"])
            cursor = more["nextCursor"]
        flagged = [row for row in items if "unavailableValue" in row]
        labeled, = flagged
        self.assertEqual(labeled["unavailableValue"], {"field": "partId", "label": "Article"})
        self.assertEqual(labeled["kind"], "source_row")
        self.assertEqual(labeled["locator"], {"kind": "page", "page": 3, "fragment": 3, "row": 2,
                                              "sheet": None, "range": None, "column": None, "line": None})
        raw, = labeled["fields"]
        self.assertEqual((raw["field"], raw["literal"], raw["normalized"]), ("sourceText", "Article", None))
        self.assertEqual(raw["evidence"][0]["locator"], labeled["locator"])
        title, = [row for row in items if row["locator"]["page"] == 3 and row["locator"]["row"] == 1]
        self.assertEqual(title["label"], "PAGE ROGNEE")
        self.assertNotIn("unavailableValue", title)
        self.assertTrue(any(row["kind"] == "header" for row in items))
        selectors = {"rowKey": labeled["rowKey"], "projectionVersion": page["projectionVersion"],
                     "sourceFingerprint": page["sourceFingerprint"]}
        exact = request(self.reader, path + "?" + urlencode(selectors))
        self.assertEqual(exact["items"], [labeled])
        self.assertEqual(self.rows(name), persisted)

    def test_split_blocks_and_csv_blanks(self):
        """Separate independent identity blocks and units/currencies; preserve an explicitly empty CSV coordinate."""
        rows = self.rows("adjacent.xlsx")
        for num in (2, 4):
            sections = [r for r in rows if r["locator"]["row"] == num]
            self.assertEqual(len(sections), 2)
            sections.sort(key=lambda r: r["locator"]["column"])
            left, right = sections
            self.assertTrue(all(e["locator"]["column"] <= 2 for f in left["fields"] for e in f["evidence"]))
            self.assertTrue(all(e["locator"]["column"] >= 4 for f in right["fields"] for e in f["evidence"]))
            measure, = [f for f in left["fields"] if f["key"] in ("quantity", "unitCost")]
            self.assertIsNone(measure["normalized"])
        data = self.rows("position.csv")
        row, = [r for r in data if r["locator"]["row"] == 2]
        missing, = [f for f in row["fields"] if f["key"] == "quantity"]
        self.assertEqual((missing["status"], missing["normalized"]), ("missing", None))
        self.assertTrue(any(e["locator"]["row"] == 2 and e["locator"]["column"] == 2 for e in missing["evidence"]))

    def test_csv_record_recovery_without_crossing_blocks(self):
        """An uncertain identifier does not end the CSV table or grant a unit or supplier from another block."""
        rows = self.rows("separated.csv")
        for number in (2, 3):
            matching = [row for row in rows if row["locator"]["row"] == number]
            typed, = [r for r in matching if any(f["key"] == "quantity" for f in r["fields"])]
            measure, = [f for f in typed["fields"] if f["key"] == "quantity"]
            self.assertIsNone(measure["normalized"])
            self.assertTrue(all(e["locator"]["column"] <= 2 for f in typed["fields"] for e in f["evidence"]))
            self.assertTrue(any(f["literal"] in ("Separate vendor", "Another vendor")
                                for r in matching if r != typed for f in r["fields"]))


if __name__ == "__main__":
    unittest.main(verbosity=2)
