"""Restore two new private DB/original-volume pairs from one checksum-bound synthetic snapshot."""
import json
import re

from explicit_scoped_proof_stack import api_image
from origin_vault_directory_cases import stack
from scoped_product_floor_fixture import docker
from twin_recovery_state import DATABASES, assert_originals, database_state, file_volume, fixture_project
from twin_recovery_state import owned_volume, query, volume_command

LANES = ("v1b", "v1c")
DUMP = "/tmp/twin-recovery-source.dump"


def create_scratch(lane, cleanup):
    """Allocate a previously absent fixture-only volume, registering cleanup only once ownership is confirmed."""
    name = file_volume(lane)
    if name in docker("volume", "ls", "--format", "{{.Name}}").splitlines():
        raise ValueError("Refusing an already present recovery volume.")
    actual = docker("volume", "create", "--label", f"com.docker.compose.project={fixture_project()}",
                    "--label", "com.docker.compose.volume=originals", name)
    if actual != name or owned_volume(lane) != name:
        raise ValueError("Unexpected generated volume identity.")
    cleanup(remove_scratch, lane)


def remove_scratch(lane):
    """Remove only this rehearsal's newly created, presently owned, unattached recovery volume."""
    name = file_volume(lane)
    if name in docker("volume", "ls", "--format", "{{.Name}}").splitlines():
        if docker("ps", "-aq", "--filter", f"volume={name}"):
            # The old API may still mount the volume. Stop only the fixture service and detach that container.
            stack.compose("rm", "-s", "-f", "api")
        docker("volume", "rm", owned_volume(lane))


def archive_ids(utility):
    """Hash the real database dump and the frozen originals tar without trusting a mutable name or a cached digest."""
    database = stack.compose("exec", "-T", "postgres", "sha256sum", DUMP, capture=True).split()[0]
    originals = volume_command(utility, [("backup", "backup", False)], "sha256sum /backup/originals.tar").split()[0]
    if not all(re.fullmatch("[a-f0-9]{64}", value) for value in (database, originals)):
        raise ValueError("Missing checksum of the paired backup.")
    return database, originals


def freeze_twins(cleanup):
    """Stop writers and workers, capture both stores once and restore separate named clones from those same bytes."""
    fixture_project()
    stack.compose("stop", "workbook-worker", "api")
    running = stack.compose("ps", "--status", "running", "--services", capture=True).strip().splitlines()
    if running != ["postgres"]:
        raise ValueError("Source is not quiescent.")
    postgres = stack.compose("ps", "-q", "postgres", capture=True).strip()
    utility = docker("inspect", "--format", "{{.Image}}", postgres)
    original_db = database_state("source")
    original_files = assert_originals("source", utility)
    for lane in ("backup", *LANES):
        create_scratch(lane, cleanup)
    stack.compose("exec", "-T", "postgres", "pg_dump", "-Fc", "-U", "documents", "-d", DATABASES["source"], "-f", DUMP)
    volume_command(utility, [("source", "objects", False), ("backup", "backup", True)],
                   "test ! -e /backup/originals.tar; tar -C /objects -cf /backup/originals.tar .")
    pins = archive_ids(utility)
    for lane in LANES:
        if archive_ids(utility) != pins:
            raise AssertionError("The backup pair changed before restoring the next lane.")
        database = DATABASES[lane]
        query("source", f"CREATE DATABASE {database};")
        stack.compose("exec", "-T", "postgres", "pg_restore", "--exit-on-error", "--single-transaction",
                      "--no-owner", "--no-acl", "-U", "documents", "-d", database, DUMP)
        volume_command(utility, [("backup", "backup", False), (lane, "objects", True)],
                       'test -z "$(ls -A /objects)"; tar -C /objects -xf /backup/originals.tar')
        if database_state(lane) != original_db or assert_originals(lane, utility) != original_files:
            raise AssertionError("Restored clone does not equal the populated source.")
    if archive_ids(utility) != pins:
        raise AssertionError("Backup changed during restore.")
    return utility, original_db, original_files, pins


def run_clone_api(lane, binary):
    """Serve only a clone with the immutable local API ID and scoped writes off; confirm mounts and actual DB connection."""
    if lane not in LANES or not re.fullmatch(r"sha256:[a-f0-9]{64}", binary):
        raise ValueError("Only an exact binary on an isolated restored clone is permitted.")
    name = owned_volume(lane)
    stack.ENV.update(SPURS_PROOF_ENABLE="false", SPURS_SCOPE_DB=DATABASES[lane], SPURS_SCOPE_ORIGINALS=name)
    docker("tag", binary, f"{fixture_project()}-api:latest")
    stack.compose("up", "--no-build", "--no-deps", "--pull", "never", "--force-recreate", "-d", "--wait", "api")
    stack.DocumentsAPI.ready(authenticate=False)
    container = stack.compose("ps", "-q", "api", capture=True).strip()
    mounts = json.loads(docker("inspect", "--format", "{{json .Mounts}}", container))
    if api_image() != binary or [m["Name"] for m in mounts if m["Destination"] == "/data/originals"] != [name]:
        raise AssertionError("API is not serving the selected exact clone and binary.")
    # Confirm the pool actually opened connections on this lane, not merely that its configuration has a matching label.
    active = query("source", f"SELECT count(*) FROM pg_stat_activity WHERE datname='{DATABASES[lane]}' AND backend_type='client backend';")
    if int(active) < 1:
        raise AssertionError("The selected clone has no real API connection.")
