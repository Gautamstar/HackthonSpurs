"""Build invented Origin Vault inputs; do not read the answer key or call the application."""
import argparse
from io import BytesIO
from pathlib import Path
from xml.sax.saxutils import escape
from zipfile import ZipFile, ZipInfo

from PIL import Image, ImageDraw, ImageFont

from geometry_fixtures import pdf_image, pdf_stream
from printed_fixtures import office, pdf_objects

XLSX = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
PRODUCT = "SYNTH-ROTOR-01"
FIELDS = ("Line", "Input P/N", "Description", "Qty", "UoM", "Unit cost CAD",
          "Ext cost CAD", "Supplier", "Supplier ID", "Lot")
DECLARATION = ("Product", "Revision", "Line", "Part", "Country of Origin",
               "Document Type", "Valid From", "Valid To", "Supplier", "Supplier ID", "Lot")


def row_xml(number, row):
    """Encode the physical worksheet row at number, preserving blank cell positions."""
    cells = []
    for col, value in enumerate(row):
        address = f"{chr(65 + col)}{number}"
        if isinstance(value, str):
            cells.append(f'<c r="{address}" t="inlineStr"><is><t>{escape(value)}</t></is></c>')
        elif value is not None:
            cells.append(f'<c r="{address}"><v>{value}</v></c>')
    return f'<row r="{number}">{"".join(cells)}</row>'


def book(sheets):
    """Build a deterministic native workbook from ordered (name, rows) pairs."""
    buffer = BytesIO()
    sheet_ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
    rel_ns = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
    pkg_ns = "http://schemas.openxmlformats.org/package/2006/relationships"
    sheet_refs, links, types = [], [], []
    with ZipFile(BytesIO(office("xlsx", row_xml(1, ("stub",)))[2])) as template, ZipFile(buffer, "w") as out:
        def write(name, payload):
            """Write payload at package name with fixed metadata."""
            item = ZipInfo(name)
            item.create_system = 0
            out.writestr(item, payload)

        for index, (name, rows) in enumerate(sheets, 1):
            path = f"worksheets/sheet{index}.xml"
            sheet_refs.append(f'<sheet name="{escape(name)}" sheetId="{index}" r:id="rId{index}"/>')
            links.append(f'<Relationship Id="rId{index}" Type="{rel_ns}/worksheet" Target="{path}"/>')
            types.append(f'<Override PartName="/xl/{path}" ContentType="{XLSX.replace(".sheet", ".worksheet")}+xml"/>')
            xml = "".join(row_xml(n, row) for n, row in enumerate(rows, 1))
            write(f"xl/{path}", f'<worksheet xmlns="{sheet_ns}"><sheetData>{xml}</sheetData></worksheet>')
        write("_rels/.rels", template.read("_rels/.rels"))
        write("xl/workbook.xml", f'<workbook xmlns="{sheet_ns}" xmlns:r="{rel_ns}"><sheets>{"".join(sheet_refs)}</sheets></workbook>')
        write("xl/_rels/workbook.xml.rels", f'<Relationships xmlns="{pkg_ns}">{"".join(links)}</Relationships>')
        content = template.read("[Content_Types].xml").decode().split('<Override PartName="/xl/worksheets/')[0]
        write("[Content_Types].xml", content + "".join(types) + "</Types>")
    return buffer.getvalue()


def clean_bom():
    """Supply seven in-basis rows and a distinct product on a second sheet."""
    return book((
        (PRODUCT, (
            (f"{PRODUCT} Invented rotor - Engineering BOM",), ("Drawing SYN-R01 Rev R1 | Status: Released",),
            FIELDS,
            (10, "SYN-FLANGE", "Invented flange", 2, "EA", 344.9, 689.8, "Fictive Metals", "SYN-MET-1", "L-A"),
            (20, "SYN-PIN", "Invented pin", 2, "EA", 40, 80, "Fictive Metals", "SYN-MET-2", "L-B"),
            (30, "SYN-RING", "Invented ring", 3, "EA", 20, 60, "Imaginary Foundry", "SYN-FOU-1", "L-C"),
            (40, "SYN-BOLT", "Invented bolt", 4, "EA", 12.5, 50, "Imaginary Foundry", "SYN-FOU-1", "L-D"),
            (50, "SYN-WASHER", "Invented washer", 4, "EA", 10, 40, "Fictive Metals", "SYN-MET-1", "L-E"),
            (60, "SYN-NUT", "Invented nut", 2, "EA", 15, 30, "Imaginary Foundry", "SYN-FOU-1", "L-F"),
            (70, "SYN-SPACER", "Invented spacer", 1, "EA", 50.2, 50.2, "Fictive Metals", "SYN-MET-1", "L-G"),
            ("Costs in CAD per unit",), ("Cost basis date: 2026-11-01",),
        )),
        ("SYNTH-ROTOR-02", (
            ("SYNTH-ROTOR-02 Invented coupling - Engineering BOM",), ("Drawing SYN-R02 Rev R2 | Status: Released",),
            FIELDS,
            (10, "SYN-FLANGE", "Different scope flange", 1, "EA", 120, 120, "Fictive Metals", "SYN-MET-2", "L-X"),
            ("Costs in CAD per unit",), ("Cost basis date: 2026-11-01",),
        )),
    ))


def certificates():
    """Provide two current scoped claims; a separate sheet holds expired/conflicting claims."""
    return book((("Synthetic declaration", (
        DECLARATION,
        (PRODUCT, "R1", 10, "SYN-FLANGE", "Mexico", "Supplier Declaration", "2026-01-01", "2099-12-31", "Fictive Metals", "SYN-MET-1", "L-A"),
        ("SYNTH-ROTOR-02", "R2", 10, "SYN-FLANGE", "China", "Supplier Declaration", "2026-01-01", "2099-12-31", "Fictive Metals", "SYN-MET-2", "L-X"),
    )),))


def ambiguous_book():
    """Keep conflict, missing amount unit and expiry visible without guessing a join."""
    return book((("Assertions", (
        DECLARATION,
        (PRODUCT, "R1", 10, "SYN-FLANGE", "China", "Supplier Declaration", "2019-01-01", "2020-12-31", "Fictive Metals", "SYN-MET-1", "L-A"),
        (PRODUCT, "R1", 10, "SYN-FLANGE", "Inconnu", "Attestation non classée", "2026-10-01", None, "Fictive Metals", None, "L-Q"),
    )), ("Nomenclature", (
        ("Ligne", "Référence", "Description", "Quantité", "Unité", "Coût unitaire", "Coût étendu", "Devise"),
        (10, "SYN-FLANGE", "Bride", "2", "EA", "344,90", "689,80", None),
        ("Ligne", "Référence", "Description", "Quantité", "Unité", "Coût unitaire", "Coût étendu", "Devise"),
        (20, "SYN-PIN", "Axe", None, "EA", None, None, None),
    ))))


def draw_scan(lines):
    """Render ordered rows of (x, y, text) into one image-only page."""
    page = Image.new("RGB", (1000, 600), "white")
    draw = ImageDraw.Draw(page)
    font = ImageFont.load_default(size=30)
    for x, y, label in lines:
        draw.text((x, y), label, font=font, fill="black")
    return page


def ambiguous_scan():
    """Produce a scanned table, separate label, and visibly cropped page with no text layer."""
    pages = (
        draw_scan(((70, 50, "BORDEREAU INVENTE"), (70, 150, "Article"), (350, 150, "Lot"), (580, 150, "Origine"),
                   (70, 220, "SYN-FLANGE"), (350, 220, "L-A"), (580, 220, "Mexique"),
                   (70, 290, "SYN-PIN"), (350, 290, "L-B"), (580, 290, "Inconnu"))),
        draw_scan(((70, 50, "ETIQUETTE INVENTEE"), (70, 150, "Article : SYN-FLANGE"),
                   (70, 220, "Lot : L-A"), (70, 290, "Origine : Chine"))),
        draw_scan(((70, 70, "PAGE ROGNEE"), (920, 240, "Article SYN-UNREADABLE"))),
    )
    kids = " ".join(f"{3 + i * 3} 0 R" for i in range(len(pages)))
    objects = ["<< /Type /Catalog /Pages 2 0 R >>", f"<< /Type /Pages /Count {len(pages)} /Kids [{kids}] >>"]
    for idx, page in enumerate(pages):
        image, content = 4 + idx * 3, 5 + idx * 3
        objects.extend((f"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 500 300] /Contents {content} 0 R "
                        f"/Resources << /XObject << /Scan {image} 0 R >> >> >>",
                        pdf_image(page), pdf_stream(b"q 500 0 0 300 0 0 cm /Scan Do Q")))
    return pdf_objects(objects)


def originals():
    """Return source names mapped to admitted media types and the exact invented bytes."""
    return {
        "invented-multi-bom.xlsx": (XLSX, clean_bom()),
        "invented-scoped-declaration.xlsx": (XLSX, certificates()),
        "invented-ambiguous.xlsx": (XLSX, ambiguous_book()),
        "invented-ambiguous-scan.pdf": ("application/pdf", ambiguous_scan()),
    }


def main():
    """Materialize originals at the requested output directory without replacing files."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    for name, (_, data) in originals().items():
        with (args.output / name).open("xb") as output:
            output.write(data)


if __name__ == "__main__":
    main()
