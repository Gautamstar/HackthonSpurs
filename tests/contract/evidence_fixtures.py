"""Generate the invented Track 2 reference originals without external services."""
import argparse
from pathlib import Path
import struct
import sys
from xml.sax.saxutils import escape
import zlib

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "integration"))
from printed_fixtures import office, pdf


LABEL_FONT = {
    " ": (0, 0, 0, 0, 0, 0, 0), ".": (0, 0, 0, 0, 0, 12, 12),
    "0": (14, 17, 19, 21, 25, 17, 14), "1": (4, 12, 4, 4, 4, 4, 14),
    "2": (14, 17, 1, 2, 4, 8, 31), "3": (30, 1, 1, 14, 1, 1, 30),
    "6": (6, 8, 16, 30, 17, 17, 14), "7": (31, 1, 2, 4, 8, 8, 8),
    "9": (14, 17, 17, 15, 1, 2, 12), "A": (14, 17, 17, 31, 17, 17, 17),
    "G": (14, 17, 16, 23, 17, 17, 15), "H": (17, 17, 17, 31, 17, 17, 17),
    "I": (14, 4, 4, 4, 4, 4, 14), "L": (16, 16, 16, 16, 16, 16, 31),
    "N": (17, 25, 21, 19, 17, 17, 17), "O": (14, 17, 17, 17, 17, 17, 14),
    "P": (30, 17, 17, 30, 16, 16, 16), "R": (30, 17, 17, 30, 20, 18, 17),
    "S": (15, 16, 16, 14, 1, 1, 30), "T": (31, 4, 4, 4, 4, 4, 4),
    "U": (17, 17, 17, 17, 17, 17, 14),
}


def label_png():
    """Encode the invented label with three visible rows and a deliberately obliterated origin."""
    width, height = 400, 100
    pixels = [bytearray(b"\xff" * width) for _ in range(height)]
    for y, text in [(8, "PART P7 LOT A1 SUP S1"), (38, "HS 7326.90"), (68, "ORIGIN")]:
        for i, char in enumerate(text):
            for dy, row in enumerate(LABEL_FONT[char]):
                for dx in range(5):
                    if row & (16 >> dx):
                        x = 12 + i * 18 + dx * 3
                        for dy_scale in range(3):
                            pixels[y + dy * 3 + dy_scale][x:x + 3] = b"\x00" * 3
    for y in range(66, 92):
        for x in range(124, 228):
            pixels[y][x] = 0 if (x + y) % 5 < 3 else 115
    data = b"".join(b"\0" + row for row in pixels)
    return (b"\x89PNG\r\n\x1a\n" + png_chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 0, 0, 0, 0))
            + png_chunk(b"IDAT", zlib.compress(data, level=0)) + png_chunk(b"IEND", b""))


def png_chunk(kind, payload):
    """Build a PNG chunk from its four-byte kind and binary payload."""
    return struct.pack(">I", len(payload)) + kind + payload + struct.pack(">I", zlib.crc32(kind + payload))


def bom_rows():
    """Write native worksheet rows with a typed amount and an explicit unit cell."""
    cells = [
        ("Product", "Line", "Part", "Lot", "Supplier", "Net mass", "Unit"),
        ("P100", "L01", "P7", "A1", "S1", "0.125", "kg"),
    ]
    rows = []
    for y, row in enumerate(cells, 1):
        xml = []
        for x, value in enumerate(row):
            ref = f"{chr(ord('A') + x)}{y}"
            if ref == "F2":
                xml.append(f'<c r="{ref}"><v>{value}</v></c>')
            else:
                xml.append(f'<c r="{ref}" t="inlineStr"><is><t>{escape(value)}</t></is></c>')
        rows.append(f'<row r="{y}">{"".join(xml)}</row>')
    return "".join(rows)


def originals():
    """Return stable synthetic source names mapped to their exact original bytes."""
    return {
        "bom.xlsx": office("xlsx", worksheet_rows=bom_rows())[2],
        "invoice.pdf": pdf(2, [
            ["SYNTHETIC SUPPLIER INVOICE", "PART P7 LOT A1 SUP S1", "UNIT COST EUR 12.50"],
            ["INVOICE APPENDIX", "SUGGESTED HS 7318.15", "SUPPLIER ADDRESS: DEMO CITY, CA"],
        ]),
        "label.png": label_png(),
        "other-lot.pdf": pdf(1, [["SYNTHETIC SUPPLIER INVOICE", "PART P7 LOT Z9 SUP S1", "UNIT COST EUR 1.00"]]),
        "irrelevant.pdf": pdf(1),
        "supplier-web.html": (
            b'<!doctype html>\n<html lang="en"><meta charset="utf-8"><title>Synthetic supplier snapshot</title>\n'
            b'<p>PART P7 LOT A1 SUP S1</p>\n<p>ORIGIN: UNKNOWN</p>\n</html>\n'
        ),
    }


def main():
    """Materialize the synthetic originals in the requested directory without replacing any file."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    for name, content in originals().items():
        with (args.output / name).open("xb") as output:
            output.write(content)


if __name__ == "__main__":
    main()
