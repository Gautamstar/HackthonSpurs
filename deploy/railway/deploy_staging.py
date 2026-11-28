"""Publish only to the existing staging instances; verify the SHA at the unchanged public URL."""
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import json
import os
import re
import shutil
import subprocess
import tempfile
import time
from urllib.error import HTTPError, URLError
from urllib.request import urlopen

from build_context import ROOT, build

PROJECT = "d57ab584-5a3d-4502-8de5-2a42321015ad"
STAGING = "47620af6-3dd3-43e3-a368-dd7d97c61750"
ORIGIN = "https://web-staging-bf82b9b8.up.railway.app"
SERVICES = {
    "api": "7d21fcec-eaa8-49a4-aebb-918366883da9",
    "spur-reader": "84dddc3b-8570-43f1-9b30-1cf308bda612",
    "spur-worker": "402869d8-68f1-40d3-a1aa-acfe7570232e",
    "spur-index-worker": "bb13ea14-1bce-4d98-99be-2279a005054b",
    "web": "699610b4-7981-4700-beb5-75a0ec451e06",
}


def railway(*args):
    """Do not stream CLI diagnostics containing service configuration or application logs."""
    result = subprocess.run([shutil.which("railway"), *args], cwd=ROOT, text=True, capture_output=True)
    if result.returncode:
        raise RuntimeError(f"Railway {args[0]} failed (exit {result.returncode}); inspect staging in Railway")
    return result.stdout


def deploy(name, parent):
    """Wait for this upload, not a previously healthy instance."""
    path = parent / name
    build(name, path)
    result = railway("up", str(path), "--path-as-root", "--no-gitignore", "--project", PROJECT,
                     "--environment", STAGING, "--service", SERVICES[name], "--detach")
    match = re.search(r"[?&]id=([0-9a-f-]{36})", result)
    if not match:
        raise RuntimeError(f"{name}: upload did not return a deployment ID")
    deployment = match[1]
    print(f"{name}: {deployment}", flush=True)
    for _ in range(120):
        rows = json.loads(railway("deployment", "list", "--service", SERVICES[name], "--environment", STAGING, "--json"))
        state = next((r["status"] for r in rows if r["id"] == deployment), None)
        if state == "SUCCESS":
            print(f"{name}: healthy", flush=True)
            return
        if state in {"FAILED", "CRASHED", "REMOVED", "SKIPPED", "SLEEPING", "NEEDS_APPROVAL"}:
            raise RuntimeError(f"{name}: {state}")
        time.sleep(6)
    raise TimeoutError(name)


def verify(revision):
    """Check the domain and revision plus anonymous API rejection through the same web proxy."""
    for _ in range(30):
        try:
            with urlopen(ORIGIN + "/release.json", timeout=10) as response:
                if response.geturl() != ORIGIN + "/release.json" or json.load(response) != {"revision": revision}:
                    raise ValueError("old revision")
            try:
                urlopen(ORIGIN + "/api/auth/me", timeout=10).close()
            except HTTPError as error:
                if error.code == 401 and error.geturl() == ORIGIN + "/api/auth/me":
                    print(f"Verified {revision} at {ORIGIN}; anonymous API returned 401", flush=True)
                    return
        except (OSError, ValueError, URLError):
            pass
        time.sleep(4)
    raise RuntimeError("Public staging did not serve the expected revision and API response")


if __name__ == "__main__":
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    if os.getenv("GITHUB_ACTIONS") and (os.getenv("GITHUB_SHA") != revision or not os.getenv("RAILWAY_TOKEN")):
        raise RuntimeError("Refusing unbound CI release")
    if subprocess.check_output(["git", "status", "--porcelain"], cwd=ROOT):
        raise RuntimeError("Refusing to stamp an uncommitted tree")
    parent = ROOT / ".local"
    parent.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=parent) as tmp:
        build_root = Path(tmp)
        deploy("api", build_root)  # applies additive staging migrations before new consumers start
        with ThreadPoolExecutor(max_workers=3) as pool:
            list(pool.map(lambda name: deploy(name, build_root), ("spur-reader", "spur-worker", "spur-index-worker")))
        deploy("web", build_root)
    verify(revision)
