"""Small invented, printable multi-format documents for the private reader test."""
import io
import zipfile
import random
import struct
import zlib


def pdf(count, page_lines=None):
    """Create count PDF pages; optional page_lines supply literal text rows for each page."""
    pages = " ".join(f"{4 + 2 * i} 0 R" for i in range(count))
    objects = ["<< /Type /Catalog /Pages 2 0 R >>", f"<< /Type /Pages /Count {count} /Kids [{pages}] >>",
               "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"]
    for i in range(count):
        lines = page_lines[i] if page_lines is not None else ("SPUR OCR DEMO", f"Page {i + 1} of {count}")
        escaped = (line.replace("\\", "\\\\").replace("(", "\\(").replace(")", "\\)") for line in lines)
        size = 12 if page_lines is not None else 22
        stream = f"BT /F1 {size} Tf 35 180 Td " + " 0 -36 Td ".join(f"({line}) Tj" for line in escaped) + " ET"
        objects += [f"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 260] /Contents {5 + 2 * i} 0 R "
                    "/Resources << /Font << /F1 3 0 R >> >> >>",
                    f"<< /Length {len(stream)} >>\nstream\n{stream}\nendstream"]
    return pdf_objects(objects)


def pdf_objects(objects):
    """Frame the ordered ASCII or binary PDF objects with a byte-accurate cross-reference table."""
    data, offsets = bytearray(b"%PDF-1.4\n"), [0]
    for n, obj in enumerate(objects, 1):
        offsets.append(len(data))
        data.extend(f"{n} 0 obj\n".encode() + (obj.encode() if isinstance(obj, str) else obj) + b"\nendobj\n")
    start = len(data)
    data.extend(f"xref\n0 {len(offsets)}\n0000000000 65535 f \n".encode())
    for pos in offsets[1:]:
        data.extend(f"{pos:010d} 00000 n \n".encode())
    data.extend(f"trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n".encode())
    return bytes(data)


def office(ext, worksheet_rows=None):
    """Build a tiny OOXML package for ext; XLSX can take explicit sheetData worksheet_rows XML."""
    base = "http://schemas.openxmlformats.org"
    rel = base + "/officeDocument/2006/relationships"
    pkg = base + "/package/2006/relationships"
    sheet = base + "/spreadsheetml/2006/main"
    slides = base + "/presentationml/2006/main"
    word = base + "/wordprocessingml/2006/main"
    if ext == "docx":
        subtype, main, child, target = "wordprocessingml.document", "word/document.xml", None, None
        content = f'<w:document xmlns:w="{word}"><w:body><w:p><w:r><w:t>Demo</w:t></w:r></w:p></w:body></w:document>'
    elif ext == "xlsx":
        subtype, main, child, target = "spreadsheetml.sheet", "xl/workbook.xml", "worksheet", "worksheets/sheet1.xml"
        content = (f'<workbook xmlns="{sheet}" xmlns:r="{rel}"><sheets>'
                   '<sheet name="Demo" sheetId="1" r:id="rId1"/></sheets></workbook>')
        rows = ('<row r="1"><c r="A1" t="inlineStr"><is><t>Demo</t></is></c></row>'
                if worksheet_rows is None else worksheet_rows)
        child_xml = f'<worksheet xmlns="{sheet}"><sheetData>{rows}</sheetData></worksheet>'
    else:
        subtype, main, child, target = "presentationml.presentation", "ppt/presentation.xml", "slide", "slides/slide1.xml"
        content = (f'<p:presentation xmlns:p="{slides}" xmlns:r="{rel}"><p:sldIdLst>'
                   '<p:sldId id="256" r:id="rId1"/></p:sldIdLst><p:sldSz cx="9144000" cy="6858000"/>'
                   '<p:notesSz cx="6858000" cy="9144000"/></p:presentation>')
        child_xml = f'<p:sld xmlns:p="{slides}"><p:cSld><p:spTree/></p:cSld></p:sld>'
    mime = "application/vnd.openxmlformats-officedocument." + subtype
    override = f'<Override PartName="/{main}" ContentType="{mime}.main+xml"/>'
    def relationship(kind, path):
        """Link the package part at path using the requested relationship kind."""
        return f'<Relationships xmlns="{pkg}"><Relationship Id="rId1" Type="{rel}/{kind}" Target="{path}"/></Relationships>'
    def entry(path):
        """Give an evidence workbook entry fixed, portable ZIP metadata; otherwise keep legacy behavior."""
        if worksheet_rows is None:
            return path
        part = zipfile.ZipInfo(path)
        part.create_system = 0
        return part
    buffer = io.BytesIO()
    with zipfile.ZipFile(buffer, "w", zipfile.ZIP_DEFLATED) as archive:
        archive.writestr(entry("_rels/.rels"), relationship("officeDocument", main))
        archive.writestr(entry(main), content)
        if child:
            folder, name = main.split("/")
            archive.writestr(entry(f"{folder}/_rels/{name}.rels"), relationship(child, target))
            archive.writestr(entry(f"{folder}/{target}"), child_xml)
            part_type = mime.rsplit(".", 1)[0] + "." + child + "+xml"
            override += f'<Override PartName="/{folder}/{target}" ContentType="{part_type}"/>'
        archive.writestr(entry("[Content_Types].xml"), f'<Types xmlns="{base}/package/2006/content-types">'
                         '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
                         f'<Default Extension="xml" ContentType="application/xml"/>{override}</Types>')
    return ext, mime, buffer.getvalue(), 1


def budget_png(noisy):
    """Encode invented RGB rows without compression; noisy pixels cannot compress below 90,000 bytes."""
    width, height = 240, 160
    rng = random.Random(184)
    rows = [rng.randbytes(width * 3) if noisy else bytes([25, 130, 220, 70, 25, 155]) * (width // 2)
            for _ in range(height)]
    def chunk(tag, value):
        """Wrap a PNG tag and value with their length and CRC."""
        return struct.pack(">I", len(value)) + tag + value + struct.pack(">I", zlib.crc32(tag + value))
    return (bytes.fromhex("89504e470d0a1a0a") + chunk(b"IHDR", struct.pack(">2I5B", width, height, 8, 2, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(b"".join(bytes(1) + row for row in rows), 0)) + chunk(b"IEND", b""))


def grayscale_sheet():
    """Render a deterministic bright paper texture with dark marks; lossless PNG exceeds the OCR budget."""
    width, height = 750, 420
    rng = random.Random(125)
    rows = [bytes(0 if y % 35 < 9 and 48 < x < 660 and x % 32 < 10 else rng.randrange(215, 256)
                  for x in range(width)) for y in range(height)]

    def chunk(kind, payload):
        """Encode a PNG kind and payload with its length and checksum."""
        return struct.pack(">I", len(payload)) + kind + payload + struct.pack(">I", zlib.crc32(kind + payload))

    return (bytes.fromhex("89504e470d0a1a0a") + chunk(b"IHDR", struct.pack(">2I5B", width, height, 8, 0, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(b"".join(bytes(1) + row for row in rows))) + chunk(b"IEND", b""))
