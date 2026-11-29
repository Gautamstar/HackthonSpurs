"""Validate release packaging and bindings without contacting Railway or using secrets."""
import json
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "deploy/railway"))
import build_context
import deploy_staging


class RailwayContexts(unittest.TestCase):
    def test_private_images_have_disjoint_entrypoints(self):
        """Package all worker and web contexts and assert their stage, entrypoint and release guard."""
        scratch = ROOT / ".local"
        scratch.mkdir(exist_ok=True)
        with TemporaryDirectory(dir=scratch) as directory:
            for service in ("local-reading-worker", "observations-worker", "spur-worker", "web"):
                with self.subTest(service=service):
                    target = Path(directory) / service
                    build_context.build(service, target)
                    self.assertFalse(any(p.name.startswith(".env") for p in target.rglob("*")))
                    dockerfile = (target / "Dockerfile").read_text()
                    if service == "web":
                        self.assertIn('if [ -n "$VITE_DEMO_ADMIN_PASSWORD" ]', dockerfile)
                        self.assertIn("fi && npm run build", dockerfile)
                        self.assertNotIn("\nRUN npm run build", dockerfile)
                    elif service == "local-reading-worker":
                        self.assertIn("FROM local-pdf AS staging-runtime", dockerfile)
                        self.assertIn('"/app/document-workers.sh", "native"', dockerfile)
                    elif service == "observations-worker":
                        self.assertIn("FROM fixture AS staging-runtime", dockerfile)
                        self.assertIn('"/app/document-workers.sh", "observations"', dockerfile)
                    else:
                        self.assertFalse((target / "document-workers.sh").exists())
                        self.assertIn('"Workbook__Worker=false", "Pdf__Worker=false"', dockerfile)

    def test_changed_web_recipe_fails_closed(self):
        """Refuse to generate a staging image if the source web build no longer has the guarded step."""
        with self.assertRaisesRegex(ValueError, "guarded"):
            build_context.protect_web("FROM synthetic\nRUN npm run compile\n")


class RailwayBindings(unittest.TestCase):
    native = "11111111-1111-4111-8111-111111111111"
    observation = "22222222-2222-4222-8222-222222222222"
    config = {
        "RAILWAY_TOKEN": "synthetic-presence-only",
        "RAILWAY_STAGING_LOCAL_READING_SERVICE_ID": native,
        "RAILWAY_STAGING_OBSERVATIONS_SERVICE_ID": observation,
    }

    def test_missing_and_duplicate_ids_do_not_contact_railway(self):
        """Reject missing, malformed or reused dedicated targets even before the metadata query."""
        for invalid in ("", "wrong", self.observation, deploy_staging.SERVICES["api"]):
            config = dict(self.config, RAILWAY_STAGING_LOCAL_READING_SERVICE_ID=invalid)
            with patch.object(deploy_staging, "railway") as railway:
                with self.assertRaisesRegex(RuntimeError, "staging binding"):
                    deploy_staging.bound_services(config)
                railway.assert_not_called()

    def test_ids_must_belong_to_the_pinned_environment_and_expected_roles(self):
        """Read only staging metadata; a syntactically valid ID alone cannot authorize an upload."""
        services = dict(deploy_staging.SERVICES, **{"local-reading-worker": self.native,
                                                  "observations-worker": self.observation})
        members = [{"id": service_id, "name": name} for name, service_id in services.items()]
        with patch.object(deploy_staging, "railway", return_value=json.dumps(members)) as railway:
            self.assertEqual(deploy_staging.bound_services(self.config), services)
            railway.assert_called_once_with("service", "status", "--all", "--environment",
                                            deploy_staging.STAGING, "--json")
        for bad in (members[:-1], members[:-1] + [{"id": self.observation, "name": "not-observations"}]):
            with patch.object(deploy_staging, "railway", return_value=json.dumps(bad)):
                with self.assertRaisesRegex(RuntimeError, "actual service inventory"):
                    deploy_staging.bound_services(self.config)

    def test_account_token_is_not_a_release_binding(self):
        """Avoid a broad account token and never query metadata without a staging project token."""
        for config in (dict(self.config, RAILWAY_TOKEN=""), dict(self.config, RAILWAY_API_TOKEN="synthetic-only")):
            with patch.object(deploy_staging, "railway") as railway:
                with self.assertRaisesRegex(RuntimeError, "environment-scoped"):
                    deploy_staging.bound_services(config)
                railway.assert_not_called()


if __name__ == "__main__":
    unittest.main()
