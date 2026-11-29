"""Local, network-free regression tests for OCR band geometry."""
import importlib.util
from pathlib import Path
import tempfile
import unittest

from PIL import Image, ImageDraw, ImageOps


ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location("split_band", ROOT / "backend/Hosts/HackthonSpurs.Worker/Ocr/Rendering/split_band.py")
BANDS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(BANDS)


class BandTests(unittest.TestCase):
    def test_exact_color_reassembly_and_safe_cut(self):
        """Place content across the midpoint; require an off-center cut and identical reconstructed pixels."""
        im = Image.new("RGB", (700, 120), "white")
        draw = ImageDraw.Draw(im)
        draw.rectangle((45, 48, 605, 70), fill=(55, 8, 180))
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            directory = Path(folder)
            src, a, b = [directory / part for part in ("in.png", "a.png", "b.png")]
            im.save(src); before = src.read_bytes()
            self.assertTrue(BANDS.split(src, a, b, im.width * im.height))
            with Image.open(a) as top, Image.open(b) as bottom:
                self.assertNotIn(top.height, range(48, 72))
                self.assertEqual((top.width, bottom.width, top.height + bottom.height), (im.width, im.width, im.height))
                self.assertEqual(top.tobytes() + bottom.tobytes(), im.tobytes())
            self.assertEqual(src.read_bytes(), before)

    def test_prefer_gutter_outside_ruled_rows(self):
        """A slightly off-centre empty gutter keeps the heading and its data in the same model input."""
        im = Image.new("RGB", (800, 240), "white")
        draw = ImageDraw.Draw(im)
        for x in (30, 360, 770):
            draw.line((x, 80, x, 157), fill="black")
        for y in (80, 96, 142, 157):
            draw.line((30, y, 770, y), fill="black")
        cut = BANDS.choose_cut(im)
        self.assertIsNotNone(cut)
        self.assertTrue(cut < 80 or cut > 157)

    def test_no_safe_cut(self):
        """Do not cut through a dense region simply to satisfy the byte limit."""
        self.assertIsNone(BANDS.choose_cut(Image.new("RGB", (160, 240), "black")))

    def test_narrow_vertical_mark_is_not_a_gutter(self):
        """Refuse to slice a short thin mark whose row average looks close to white."""
        im = Image.new("RGB", (1024, 240), "white")
        ImageDraw.Draw(im).line((500, 116, 500, 124), fill="black")
        self.assertNotIn(BANDS.choose_cut(im), range(115, 127))

    def test_thin_rules_can_cross_a_gutter(self):
        """Keep the transport path for table rows separated by a clear gap between short marks."""
        im = Image.new("RGB", (1024, 240), "white")
        draw = ImageDraw.Draw(im)
        for x in (100, 500, 900):
            draw.line((x, 10, x, 230), fill="black", width=2)
        for y in (91, 136):
            draw.rectangle((320, y, 700, y + 12), fill="black")
        self.assertEqual(BANDS.choose_cut(im), 120)

    def test_rotated_jpeg_bands_follow_display_orientation(self):
        """Compare ordered crops against the orientation-adjusted decoded JPEG, without re-encoding it."""
        im = Image.new("RGB", (90, 140), "white")
        draw = ImageDraw.Draw(im)
        draw.rectangle((2, 8, 18, 23), fill=(90, 30, 110))
        draw.rectangle((67, 90, 86, 122), fill=(20, 100, 120))
        exif = im.getexif()
        exif[274] = 6
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            src, a, b = [Path(folder) / name for name in ("oriented.jpg", "upper.png", "lower.png")]
            im.save(src, exif=exif)
            self.assertTrue(BANDS.split(src, a, b, im.width * im.height))
            with Image.open(src) as original, Image.open(a) as upper, Image.open(b) as lower:
                oriented = ImageOps.exif_transpose(original)
                self.assertEqual(oriented.size, (140, 90))
                self.assertEqual((upper.width, upper.height + lower.height), oriented.size)
                self.assertEqual(upper.tobytes() + lower.tobytes(), oriented.tobytes())


if __name__ == "__main__":
    unittest.main()
