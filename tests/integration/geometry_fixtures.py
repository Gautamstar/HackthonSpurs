"""Invented source documents with controlled physical PDF and image geometry."""
import io
import random
import zlib

from PIL import Image, ImageDraw
from printed_fixtures import pdf_objects


def invoice(record, quantity, color):
    """Draw a labeled scan with the distinctive record, quantity and border color."""
    im = Image.new("RGB", (150, 135), "white")
    draw = ImageDraw.Draw(im)
    draw.rectangle((2, 2, 147, 132), outline=color, width=3)
    draw.rectangle((14, 14, 135, 28), fill=color)
    draw.text((16, 39), f"INVOICE {record}", fill="black")
    draw.text((16, 63), f"Quantity: {quantity}", fill="black")
    return im


def pdf_stream(content, fields=""):
    """Build a PDF stream for content with optional extra dictionary fields."""
    return f"<< /Length {len(content)} {fields} >>\nstream\n".encode() + content + b"\nendstream"


def pdf_image(im):
    """Encode im as one compressed RGB image XObject."""
    return pdf_stream(zlib.compress(im.tobytes()), "/Type /XObject /Subtype /Image /BitsPerComponent 8 "
                      f"/ColorSpace /DeviceRGB /Filter /FlateDecode /Width {im.width} /Height {im.height}")


def geometry_pdf(late_failure=False):
    """Make ordered native, multi-image, rotated flattened-overlay and blank pages, or two failure-control pages."""
    a, b = invoice("A", 24, "red"), invoice("B", 86, "blue")
    flat = Image.new("RGB", (320, 135), "white")
    flat.paste(a, (0, 0))
    flat.paste(b, (170, 0))
    pages = [
        ("400 260", "", b"BT /F1 20 Tf 30 210 Td (Native first page) Tj ET"),
        ("400 260", "/CropBox [20 30 380 210]", b"q 150 0 0 135 36 53 cm /A Do Q q 150 0 0 135 213 53 cm /B Do Q "
         b"BT /F1 12 Tf 24 194 Td (Native overlay) Tj ET"),
        ("400 260", "/Rotate 90", b"q 320 0 0 135 40 60 cm /SingleImage Do Q"),
        ("400 200", "", b""),
    ]
    if late_failure:
        pages = [pages[0], ("400 300", "", b"BT /F1 20 Tf 30 210 Td (Late failure control) Tj ET")]
    else:
        pages += [pages[0]] * 7  # Exercise Poppler's two-digit page suffixes.
    kids = " ".join(f"{7 + 2 * i} 0 R" for i in range(len(pages)))
    objects = ["<< /Type /Catalog /Pages 2 0 R >>", f"<< /Type /Pages /Count {len(pages)} /Kids [{kids}] >>",
               "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>", pdf_image(a), pdf_image(b), pdf_image(flat)]
    for i, (size, attrs, contents) in enumerate(pages):
        objects.extend((f"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {size}] {attrs} /Contents {8 + 2 * i} 0 R "
                        "/Resources << /Font << /F1 3 0 R >> /XObject << /A 4 0 R /B 5 0 R /SingleImage 6 0 R >> >> >>",
                        pdf_stream(contents)))
    return pdf_objects(objects)


def banded_image():
    """Make a page whose two disjoint RGB patches jointly exceed the budget, but each side fits."""
    canvas = Image.new("RGB", (760, 400), "white")
    rng = random.Random(182)
    for y in (25, 270):
        canvas.paste(Image.frombytes("RGB", (205, 100), rng.randbytes(205 * 100 * 3)), (120, y))
    output = io.BytesIO()
    canvas.save(output, format="PNG")
    return output.getvalue()
