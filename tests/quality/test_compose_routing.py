"""Inspect Compose configuration with synthetic values; never start containers or send data."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import unittest


ROOT = Path(__file__).resolve().parents[2]
DIRECT = "postgresql://fixture:synthetic@direct.invalid/fixture"
POOLED = "postgresql://fixture:synthetic@pool.invalid/fixture"
BASE = "compose.yaml"
REMOTE = "compose.remote-db.yaml"
SPUR = "compose.spur.yaml"
NATIVE = {"workbook-worker", "pdf-worker"}
SYSTEM_KEYS = {
    "PATH", "APPDATA", "USERPROFILE", "HOMEDRIVE", "HOMEPATH", "SYSTEMROOT", "HOME",
    "TEMP", "TMP", "COMSPEC", "LOCALAPPDATA", "PATHEXT", "PROGRAMDATA", "PROGRAMFILES",
}


def compose(*files, profiles=(), pooled=True):
    """Resolve the named overlay files and optional profiles in a clean synthetic environment."""
    env = {key: value for key, value in os.environ.items() if key.upper() in SYSTEM_KEYS}
    env.update(POSTGRES_PASSWORD="synthetic", DATABASE_URL=DIRECT, COMPOSE_DISABLE_ENV_FILE="1",
               SPUR_API_KEY="synthetic-presence-only", SPUR_OCR_MODEL="synthetic",
               SPUR_OCR_ENDPOINT="https://ocr.invalid", SPUR_EMBEDDINGS_ENABLED="false")
    if pooled:
        env["DATABASE_URL_POOLED"] = POOLED
    argv = ["docker", "compose"]
    for file in files:
        argv.extend(("-f", file))
    for profile in profiles:
        argv.extend(("--profile", profile))
    result = subprocess.run([*argv, "config", "--format", "json"], cwd=ROOT, text=True,
                            env=env, check=True, capture_output=True)
    return json.loads(result.stdout)


@unittest.skipUnless(shutil.which("docker"), "Docker Compose CLI required")
class ComposeRouting(unittest.TestCase):
    def test_plain_local_native_lanes_remain_internal(self):
        """Keep provider secrets out of local workers and advisory audit off by default."""
        config = compose(BASE)
        services = config["services"]
        self.assertEqual(set(services), NATIVE | {"api", "postgres"})
        for name in NATIVE:
            self.assertEqual(set(services[name]["networks"]), {"local-reading"})
            self.assertFalse(any(key.startswith("Spur__") for key in services[name]["environment"]))
        self.assertTrue(config["networks"]["local-reading"]["internal"])
        self.assertEqual(services["api"]["environment"]["Spur__AuditEnabled"], "false")

    def test_managed_native_lanes_keep_working_without_spur(self):
        """Bind both native workers and the API to one managed queue using either URL mode."""
        for pooled in (True, False):
            services = compose(BASE, REMOTE, pooled=pooled)["services"]
            self.assertEqual(set(services), NATIVE | {"api"})
            self.assertEqual(services["api"]["environment"]["ConnectionStrings__Migrations"], DIRECT)
            for name in NATIVE | {"api"}:
                self.assertEqual(services[name]["environment"]["ConnectionStrings__Documents"],
                                 POOLED if pooled else DIRECT)
                self.assertEqual(set(services[name]["networks"]), {"default"})

    def test_managed_optional_lanes_share_queue_only_when_selected(self):
        """Keep optional worker profiles explicit and don't give the private reader database access."""
        fixture = compose(BASE, REMOTE, profiles=("synthetic",))["services"]["worker"]
        self.assertEqual(fixture["environment"]["ConnectionStrings__Documents"], POOLED)
        configuration = compose(BASE, SPUR, REMOTE)["services"]
        self.assertNotIn("spur-worker", configuration)
        self.assertNotIn("spur-index-worker", configuration)
        services = compose(BASE, SPUR, REMOTE, profiles=("managed-ocr", "semantic-index"))["services"]
        for name in NATIVE | {"api", "spur-worker", "spur-index-worker"}:
            self.assertEqual(services[name]["environment"]["ConnectionStrings__Documents"], POOLED)
        self.assertNotIn("ConnectionStrings__Documents", services["spur-reader"]["environment"])
        self.assertEqual(services["api"]["environment"]["Spur__AuditEnabled"], "false")
        self.assertEqual(services["api"]["environment"]["Spur__EmbeddingsEnabled"], "false")

    def test_fixed_demo_login_available_only_in_loopback_fixture(self):
        """Match build and seed placeholders in the isolated demo, with no SPUR service or key."""
        services = compose("compose.demo.yaml")["services"]
        web, api = services["web"], services["api"]
        self.assertFalse(any(name.startswith("spur") for name in services))
        self.assertFalse(any(key.startswith("Spur__") for key in api["environment"]))
        self.assertEqual(web["ports"][0]["host_ip"], "127.0.0.1")
        self.assertNotIn("ports", api)
        self.assertEqual(web["build"]["args"]["VITE_DEMO_ADMIN_PASSWORD"],
                         api["environment"]["Auth__DemoAdminPassword"])


if __name__ == "__main__":
    unittest.main()
