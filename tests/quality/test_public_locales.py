"""Validate completeness and the public/technical boundary of generated locale catalogs."""
import json
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from generate_backend_resources import read
from generate_public_messages import browser_messages, load_locales


class PublicLocales(unittest.TestCase):
    def setUp(self):
        """Prepare the canonical catalog and the code set required by all three languages."""
        self.resources = ROOT / "backend/Shared/HackthonSpurs.Resources"
        catalog = read(self.resources / "backend-resources.json")
        self.codes = {entry["code"] for entry in catalog["Errors"].values()}

    def test_public_projection(self):
        """Verify that only approved code text is projected, including errors stored on older receipts."""
        locales = load_locales(self.resources / "locales", self.codes, read)
        web = browser_messages(locales)
        self.assertIn("unreadable_region", self.codes)
        for language, catalog in locales.items():
            self.assertEqual(set(catalog["messages"]), self.codes)
            for code, text in catalog["messages"].items():
                self.assertIn(json.dumps(catalog["uiMessages"].get(code, text), ensure_ascii=False), web, language)
        self.assertNotIn("Auth:BootstrapPassword", web)

    def test_missing_or_invalid_translation(self):
        """A missing warning, blank fallback, unsafe extra field or partial UI override must block generation."""
        for mutation in [lambda data: data["messages"].pop("no_readable_text"),
                         lambda data: data.update(unknown=" "),
                         lambda data: data.update(ServiceDefaults={}),
                         lambda data: data["uiMessages"].pop("result_not_ready")]:
            def modified(path):
                """Apply the selected invalid mutation only to the French catalog at path."""
                data = read(path)
                if path.stem == "fr":
                    mutation(data)
                return data

            with self.assertRaises(ValueError):
                load_locales(self.resources / "locales", self.codes, modified)


if __name__ == "__main__":
    unittest.main()
