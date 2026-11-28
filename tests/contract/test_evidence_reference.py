"""Verify Track 2 reference controls, literal synthetic sources and rejection paths."""
from copy import deepcopy
import io
import json
from pathlib import Path
import re
import struct
import unittest
from unittest.mock import patch
from xml.etree import ElementTree
import zipfile
import zlib

from evidence_fixtures import originals
from evidence_reference import main, strict_object, validate
from evidence_reference_rules import ContractError, locator


MANIFEST = Path(__file__).with_name("evidence_reference.synthetic.json")


def read_manifest():
    """Load the independently authored expectations, not the generator inputs."""
    return json.loads(MANIFEST.read_text(encoding="utf-8"), object_pairs_hook=strict_object)


def citations(manifest, source_id):
    """Yield the join and all product-control citations pointing to source_id."""
    join = manifest["sources"][source_id]["join"]
    if join:
        yield join
    for control in manifest["expectations"]:
        yield from (cite for cite in control["evidence"] if cite["source"] == source_id)


class EvidenceReferenceTests(unittest.TestCase):
    """Exercise the offline contract independently from runtime reading or extraction."""

    def setUp(self):
        """Prepare the manifest and reconstruct its synthetic source bytes for each test."""
        self.manifest = read_manifest()
        self.data = originals()

    def control(self, control_id):
        """Return the fixture expectation named by control_id."""
        return next(control for control in self.manifest["expectations"] if control["id"] == control_id)

    def test_reference_binds_to_reproducible_bytes(self):
        """The curated manifest must validate and generated originals must be byte-for-byte stable."""
        self.assertEqual(originals(), self.data)
        validate(self.manifest, self.data.__getitem__)
        self.assertEqual({control["status"] for control in self.manifest["expectations"]},
                         {"supports", "conflict", "absent", "unreadable", "unknown", "not_applicable"})

    def test_pdf_quotes_are_on_the_cited_physical_pages(self):
        """Read vector text streams without the fixture generator's line metadata."""
        for source_id in ("invoice", "other_lot", "irrelevant"):
            name = self.manifest["sources"][source_id]["fileName"]
            pages = re.findall(rb"\nstream\n([^\n]+)\nendstream", self.data[name])
            for cite in citations(self.manifest, source_id):
                pos = cite["locator"]
                if cite["quote"] is None:
                    continue
                strings = re.findall(rb"\(([^()]+)\) Tj", pages[pos["page"] - 1])
                anchored_line = strings.index(cite["quote"].encode())
                if "region" in pos:
                    x, y = (35 / 400) * 10000, ((260 - 180 + 36 * anchored_line) / 260) * 10000
                    left, top, right, bottom = pos["region"]
                    self.assertTrue(left < x < right and top < y < bottom)
            if source_id == "invoice":
                self.assertEqual(len(pages), 2)
                self.assertNotIn(b"ORIGIN", b"".join(pages))

    def test_native_cells_match_join_and_quantity(self):
        """Read actual workbook parts and assert that the cited amount is a numeric cell, unlike the unit."""
        with zipfile.ZipFile(io.BytesIO(self.data["bom.xlsx"])) as book:
            workbook = ElementTree.fromstring(book.read("xl/workbook.xml"))
            self.assertEqual(workbook.find(".//{*}sheet").get("name"), "Demo")
            ws = ElementTree.fromstring(book.read("xl/worksheets/sheet1.xml"))
        cells = {cell.get("r"): cell for cell in ws.findall(".//{*}c")}
        for cite in citations(self.manifest, "bom"):
            start, end = cite["locator"]["range"].split(":")
            self.assertEqual(cite["locator"]["sheet"], "Demo")
            refs = [chr(column) + start[1:] for column in range(ord(start[0]), ord(end[0]) + 1)]
            self.assertEqual(" | ".join("".join(cells[ref].itertext()) for ref in refs), cite["quote"])
        expected = self.control("bom-mass")["expected"]
        self.assertEqual(cells["F2"].find("{*}v").text, expected["value"])
        self.assertEqual(cells["G2"].find(".//{*}t").text, expected["unit"])

    def test_image_regions_and_web_snapshot(self):
        """Check the label's anchored pixels and the exact saved HTML lines without network access."""
        png = self.data["label.png"]
        width, height = struct.unpack_from(">II", png, 16)
        start = png.index(b"IDAT")
        length = struct.unpack_from(">I", png, start - 4)[0]
        pixels = zlib.decompress(png[start + 4:start + 4 + length])
        for cite in citations(self.manifest, "label"):
            if "region" not in cite["locator"]:
                continue
            x0, y0, x1, y1 = cite["locator"]["region"]
            rows = (pixels[y * (width + 1) + 1:y * (width + 1) + width + 1]
                    for y in range(y0 * height // 10000, y1 * height // 10000))
            colors = set(b"".join(row[x0 * width // 10000:x1 * width // 10000] for row in rows))
            self.assertEqual(colors, {0, 115, 255} if cite["quote"] == "ORIGIN" else {0, 255})
        html = self.data["supplier-web.html"].decode().splitlines()
        for cite in citations(self.manifest, "website"):
            self.assertEqual(html[cite["locator"]["line"] - 1], f'<p>{cite["quote"]}</p>')

    def test_byte_change_and_untrusted_paths_fail(self):
        """A changed original or traversal name must not pass the provenance gate."""
        self.data["invoice.pdf"] += b" "
        with self.assertRaisesRegex(ContractError, "SHA-256 mismatch"):
            validate(self.manifest, self.data.__getitem__)
        self.manifest["sources"]["invoice"]["fileName"] = "../invoice.pdf"
        with self.assertRaisesRegex(ContractError, "Invalid source metadata"):
            validate(self.manifest, self.data.__getitem__)

    def test_nonmatching_sources_allow_only_inapplicability(self):
        """A valid but unrelated, mismatched or unconfirmed source cannot yield a product fact."""
        proof = self.manifest["sources"]["other_lot"]
        cost = self.control("invoice-unit-cost")["evidence"][0]
        for source_id in ("irrelevant", "other_lot"):
            with self.subTest(source=source_id):
                cost["source"] = source_id
                with self.assertRaisesRegex(ContractError, "not joined"):
                    validate(self.manifest, self.data.__getitem__)
        proof["join"]["keys"] = {"supplierId": "S1"}
        proof["relevance"] = "unconfirmed"
        cost["source"] = "invoice"
        validate(self.manifest, self.data.__getitem__)
        cost["source"] = "other_lot"
        with self.assertRaisesRegex(ContractError, "not joined"):
            validate(self.manifest, self.data.__getitem__)
        proof["relevance"] = "matching_line"
        with self.assertRaisesRegex(ContractError, "reviewed join keys"):
            validate(self.manifest, self.data.__getitem__)

    def test_location_shapes_and_bounds(self):
        """Reject invented cell geometry, inverted/beyond-limit ranges and invalid original pages/regions."""
        locator({"sheet": "Demo", "range": "XFD1048576"}, "xlsx")
        bad = [
            ("xlsx", {"page": 1}), ("xlsx", {"sheet": "Demo", "range": "G2:F2"}),
            ("xlsx", {"sheet": "Demo", "range": "A2:A1"}), ("xlsx", {"sheet": "Demo", "range": "XFE1"}),
            ("xlsx", {"sheet": "Demo", "range": "A1048577"}),
            ("pdf", {"page": 0}), ("png", {"page": 2}), ("pdf", {"page": 1, "region": [500, 0, 499, 10000]}),
            ("pdf", {"page": 1, "region": [0, 0, 10000, 10001]}), ("html", {"line": 0}),
        ]
        for kind, location in bad:
            with self.subTest(kind=kind, location=location), self.assertRaises(ContractError):
                locator(location, kind)

    def test_unsupported_values_and_collapsed_conflict_fail(self):
        """Changed units, lost conflicts and replacing unreadable with a known zero are rejected."""
        for control_id, change in [
            ("bom-mass", {"expected": {"value": "0.125", "unit": "g"}}),
            ("invoice-unit-cost", {"expected": {"value": "12.50"}}),
            ("label-origin", {"expected": {"value": "0", "unit": None}}),
            ("invoice-origin", {"status": ""}),
            ("hs-disagreement", {"evidence": self.control("hs-disagreement")["evidence"][:1]}),
        ]:
            with self.subTest(control=control_id):
                previous = deepcopy(self.manifest)
                self.control(control_id).update(change)
                with self.assertRaises(ContractError):
                    validate(self.manifest, self.data.__getitem__)
                self.manifest = previous

    def test_alias_cannot_create_a_conflict(self):
        """Two names for the same bytes and same locator are not independent observations."""
        alias = deepcopy(self.manifest["sources"]["invoice"])
        alias["fileName"] = "invoice-alias.pdf"
        self.data[alias["fileName"]] = self.data["invoice.pdf"]
        self.manifest["sources"]["invoice_alias"] = alias
        first, second = self.control("hs-disagreement")["evidence"]
        second.update(source="invoice_alias", locator=first["locator"])
        with self.assertRaisesRegex(ContractError, "Repeated evidence location"):
            validate(self.manifest, self.data.__getitem__)

    def test_hidden_duplicate_and_private_cli_error(self):
        """Malformed JSON and file diagnostics must fail without printing arbitrary input text."""
        with self.assertRaisesRegex(ContractError, "Duplicate JSON member"):
            json.loads('{"version": 0, "version": 1}', object_pairs_hook=strict_object)
        err = io.StringIO()
        with (patch("sys.argv", ["verify", "unused.json", "."]),
              patch("sys.stderr", err), patch.object(Path, "read_text", side_effect=OSError("PRIVATE-SENTINEL")),
              self.assertRaises(SystemExit) as exit_info):
            main()
        self.assertEqual(exit_info.exception.code, 1)
        self.assertNotIn("PRIVATE-SENTINEL", err.getvalue())


if __name__ == "__main__":
    unittest.main()
