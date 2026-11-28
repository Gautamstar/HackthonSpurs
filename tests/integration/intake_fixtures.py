"""Invented static controls for document intake; no renderer or provider dependencies."""
import base64
import io
import struct
import zipfile
import zlib

from printed_fixtures import pdf


def gray_png(width, height):
    """Encode a valid flat 1-bit grayscale PNG for a small or pixel-limit control."""
    def chunk(kind, value):
        """Frame the chunk kind and payload value with the required CRC."""
        return struct.pack(">I", len(value)) + kind + value + struct.pack(">I", zlib.crc32(kind + value))
    rows = bytes(((width + 7) // 8 + 1) * height)
    return (bytes.fromhex("89504e470d0a1a0a") + chunk(b"IHDR", struct.pack(">2I5B", width, height, 1, 0, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b""))


PNG = gray_png(1, 1)
JPEG = base64.b64decode("/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/wAALCAADAAQBAREA/8QAFAABAAAAAAAAAAAAAAAAAAAAAP/EABQQAQAAAAAAAAAAAAAAAAAAAAD/2gAIAQEAAD8AP//Z")


def incremental_pdf():
    """Append a synthetic title update and proper incremental xref and trailer to a one-page PDF."""
    original = pdf(1)
    previous = int(original.rsplit(b"startxref\n", 1)[1].splitlines()[0])
    info = b"6 0 obj\n<< /Title (A new title for the same unrelated page) >>\nendobj\n"
    archive = (f"xref\n6 1\n{len(original):010d} 00000 n \ntrailer\n"
               f"<< /Size 7 /Root 1 0 R /Info 6 0 R /Prev {previous} >>\n"
               f"startxref\n{len(original) + len(info)}\n%%EOF\r\n \t\r\n").encode()
    return original + info + archive


def rewrite_package(source, changes):
    """Return a new ZIP with bytes from source and the named replacements or additions in changes."""
    buffer = io.BytesIO()
    with zipfile.ZipFile(io.BytesIO(source)) as old, zipfile.ZipFile(buffer, "w", zipfile.ZIP_DEFLATED) as new:
        for path in old.namelist():
            if path not in changes:
                new.writestr(path, old.read(path))
        for path, content in changes.items():
            new.writestr(path, content)
    return buffer.getvalue()
