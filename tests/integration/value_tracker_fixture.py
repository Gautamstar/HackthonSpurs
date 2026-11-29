"""Invented native workbooks for the black-box value tracker regression."""
import io
import uuid
from xml.sax.saxutils import escape
from zipfile import ZipFile

from document_fixtures import form
from printed_fixtures import office
from workspace_client import REQUEST_HEADER, call

PRODUCT = "SYNTH-FRAME-301"


def workbook(sheet, rows):
    """Encode literal text and numeric cells on one deliberately named native sheet."""
    def row_xml(number, row):
        """Write one physical row, preserving positions of blank cells."""
        cells = []
        for column, value in enumerate(row):
            address = f"{chr(65 + column)}{number}"
            if isinstance(value, str):
                cells.append(f'<c r="{address}" t="inlineStr"><is><t>{escape(value)}</t></is></c>')
            elif value is not None:
                cells.append(f'<c r="{address}"><v>{value}</v></c>')
        return f'<row r="{number}">{"".join(cells)}</row>'

    _, mime, data, _ = office("xlsx", "".join(row_xml(i, row) for i, row in enumerate(rows, 1)))
    output = io.BytesIO()
    with ZipFile(io.BytesIO(data)) as original, ZipFile(output, "w") as renamed:
        for entry in original.infolist():
            payload = original.read(entry)
            if entry.filename == "xl/workbook.xml":
                payload = payload.replace(b'name="Demo"', f'name="{escape(sheet)}"'.encode())
            renamed.writestr(entry, payload)
    return mime, output.getvalue()


def bom(revision, missing=False):
    """Publish three input values of 15, 25 and 60 CAD; the optional third missing value is not zero."""
    return workbook(PRODUCT, [
        (f"{PRODUCT} Invented frame - Engineering BOM",),
        (f"Drawing SYN-D301 Rev {revision} | Status: Released",),
        ("Line", "Input P/N", "Description", "Qty", "UoM", "Unit cost CAD", "Ext cost CAD",
         "Supplier", "Suggested HS code", "Country of Origin"),
        (10, "SYN-PIN", "Invented pin", 3, "EA", 5, 15, "Invented Fasteners", "7318.15", None),
        (20, "SYN-CAP", "Invented cap", 1, "EA", 25, 25, "Invented Castings", "7326.90", None),
        (30, "SYN-RAIL", "Invented rail", 2, "EA", 30 if not missing else None, 60 if not missing else None,
         "Invented Hardware", "7216.61", "United States"),
        ("Costs in CAD per unit",),
    ])


def declaration():
    """Supply two located claims with explicit supplier-declaration type and expiry on the same native rows."""
    return workbook("Invented Declaration", [
        ("Product", "Line", "Part", "Country of Origin", "Document Type", "Valid To"),
        (PRODUCT, 10, "SYN-PIN", "Mexico", "Supplier Declaration", "2099-12-31"),
        (PRODUCT, 20, "SYN-CAP", "China", "Supplier Declaration", "2099-12-31"),
    ])


def costing():
    """Report standard finished-unit cost with an explicit basis but no BOM revision."""
    return workbook("Standard Costing", [
        ("Standard Costing 2026",), ("All costs CAD per unit",),
        ("Part no.", "Material CAD", "Conversion CAD", "Unit cost CAD"), (PRODUCT, 100, 25, 125),
    ])


def upload(base, cookie, name, book):
    """Send fixture workbook bytes to the real local worker via the upload endpoint."""
    mime, data = book
    body, content_type = form([("file", name, mime, data)])
    status, _, result = call(base, "/api/documents", body, {
        "Cookie": cookie, "Content-Type": content_type, "Idempotency-Key": str(uuid.uuid4()), **REQUEST_HEADER})
    if status != 202:
        raise AssertionError(f"Synthetic value-tracker fixture admission returned {status}: {result}")
    return result["id"]
