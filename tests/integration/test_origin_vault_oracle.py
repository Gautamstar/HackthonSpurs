"""Verify the synthetic source answer key without loading worker or API output."""
from decimal import Decimal
from io import BytesIO
import re
import unittest
from xml.etree import ElementTree as ET
from zipfile import ZipFile

from origin_vault_fixtures import originals
from origin_vault_metrics import load_oracle, workbook_fields

REL_ID = "{http://schemas.openxmlformats.org/officeDocument/2006/relationships}id"


def workbook_cells(data):
    """Read sheets and literal A1 cells from the original XLSX bytes using independent ZIP/XML inspection."""
    sheets = {}
    with ZipFile(BytesIO(data)) as archive:
        root = ET.fromstring(archive.read("xl/workbook.xml"))
        rels = ET.fromstring(archive.read("xl/_rels/workbook.xml.rels"))
        paths = {link.attrib["Id"]: link.attrib["Target"] for link in rels}
        for sheet in root.findall(".//{*}sheet"):
            xml = ET.fromstring(archive.read("xl/" + paths[sheet.attrib[REL_ID]]))
            cells = xml.findall(".//{*}c")
            sheets[sheet.attrib["name"]] = {cell.attrib["r"]: "".join(cell.itertext()) for cell in cells}
    return sheets


class OriginVaultOracle(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Materialize the invented original bytes and load the separate source annotations."""
        cls.sources = originals()
        cls.oracle = load_oracle()

    def test_all_quoted_cells_at_exact_sheet_and_row(self):
        """Validate all indexed data fields and document metadata against real native original cells."""
        self.assertEqual(set(self.sources), {*self.oracle["workbooks"], self.oracle["pdf"]["source"]})
        for fixture, workbook in self.oracle["workbooks"].items():
            source_sheets = workbook_cells(self.sources[fixture][1])
            self.assertEqual(set(source_sheets), set(workbook["sheets"]))
            for name, sheet in workbook["sheets"].items():
                actual = source_sheets[name]
                expected = dict(sheet.get("metadata", {}))
                for _, fields in workbook_fields(sheet):
                    expected.update({cell: quote for cell, (_, quote, _) in fields.items()})
                self.assertEqual({cell: actual.get(cell) for cell in expected}, expected, (fixture, name))
                for number, row in enumerate(sheet["rows"], sheet["rowStart"]):
                    if row is None:
                        continue
                    for col, value in enumerate(row):
                        if value is None:
                            self.assertNotIn(f"{chr(65 + col)}{number}", actual)
        french = workbook_cells(self.sources["invented-ambiguous.xlsx"][1])["Nomenclature"]
        self.assertEqual([french[f"{col}1"] for col in "ABCDEFGH"], [french[f"{col}3"] for col in "ABCDEFGH"])

    def test_seven_line_coverage_is_independent_decimal_arithmetic(self):
        """Recompute selected denominator, link contribution and next unknown using original physical cells."""
        ref = self.oracle["coverage"]
        original = workbook_cells(self.sources[ref["source"]][1])[ref["sheet"]]
        values = {original[f"A{row}"]: Decimal(original[f"G{row}"]) for row in range(4, 11)}
        covered = Decimal(original["G4"])
        denomination = sum(values.values())
        self.assertEqual((len(values), denomination), (ref["lineCount"], Decimal(ref["denominator"])))
        self.assertEqual((covered, covered, denomination - covered),
                         tuple(Decimal(ref[key]) for key in ("knownAfterMatchingLink", "regionalAfterMatchingLink",
                                                             "unknownAfterMatchingLink")))
        self.assertEqual(100 * covered / denomination, Decimal(ref["knownPercentAfterMatchingLink"]))
        remaining = {line: amount for line, amount in values.items() if line != "10"}
        self.assertEqual(max(remaining, key=remaining.get), ref["largestUnknownLineAfterMatchingLink"])

    def test_pdf_has_separate_scan_only_original_pages(self):
        """Verify source structure and bounded page-region annotations, not OCR quality."""
        pdf = self.sources[self.oracle["pdf"]["source"]][1]
        self.assertEqual(len(re.findall(rb"/Type /Page\b", pdf)), 3)
        self.assertEqual(len(re.findall(rb"/Subtype /Image\b", pdf)), 3)
        for row in self.oracle["pdf"]["rows"] + self.oracle["pdf"]["incomplete"]:
            x1, y1, x2, y2 = row["region"]
            self.assertTrue(0 <= x1 < x2 <= 10000 and 0 <= y1 < y2 <= 10000 and 1 <= row["page"] <= 3)


if __name__ == "__main__":
    unittest.main()
