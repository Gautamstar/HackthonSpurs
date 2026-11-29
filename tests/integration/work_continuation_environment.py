"""Prepare previous and current API binaries on the same disposable work-continuation workspace."""
import os
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
from zipfile import ZipFile

from observation_test_environment import configure, stack

PRIOR = "c55e3502797a305bdfa9140ab0fa016d8d8a80ee"
MIGRATION = "20261129111000_WorkContinuation"
VARIANT = "WORK_CONTINUATION_TEST_VARIANT"


def prepare(cleanup):
    """Provision this fixture's network and old API image without using any developer settings or data."""
    configure()
    stack.ENV["COMPOSE_FILE"] += os.pathsep + "tests/integration/compose.work-continuation-test.yaml"
    local = stack.ROOT / ".local"
    local.mkdir(exist_ok=True)
    with TemporaryDirectory(prefix="prior-continuation-", dir=local) as directory:
        archive = Path(directory) / "prior.zip"
        subprocess.run(["git", "archive", "--format=zip", "-o", archive, PRIOR, "backend", ".dockerignore"],
                       cwd=stack.ROOT, check=True)
        with ZipFile(archive) as source:
            source.extractall(directory)
        archive.unlink()
        subprocess.run(["docker", "build", "-f", "backend/Hosts/HackthonSpurs.Api/Dockerfile",
                        "-t", f"{stack.PROJECT}-api-prior", "."], cwd=directory, env=stack.ENV, check=True)
    cleanup(dispose)
    stack.ENV[VARIANT] = "prior"
    stack.compose("up", "--build", "-d", "--wait", "postgres")
    stack.compose("build", "workbook-worker")
    stack.compose("up", "--no-build", "--no-deps", "-d", "--wait", "api", "workbook-worker")
    stack.DocumentsAPI.ready()


def switch(variant, build=False):
    """Recreate only this fixture's API using the selected previous or current binary."""
    stack.ENV[VARIANT] = variant
    if build:
        stack.compose("build", "api")
    stack.compose("up", "--no-build", "--no-deps", "--force-recreate", "-d", "--wait", "api")
    stack.DocumentsAPI.ready()


def dispose():
    """Remove only the disposable test project and its two uniquely named API images."""
    try:
        stack.compose("down", "-v", "--remove-orphans", "--rmi", "local")
    finally:
        subprocess.run(["docker", "image", "rm", f"{stack.PROJECT}-api-prior", f"{stack.PROJECT}-api-current"],
                       cwd=stack.ROOT, env=stack.ENV, stdout=subprocess.DEVNULL,
                       stderr=subprocess.DEVNULL, check=False)
