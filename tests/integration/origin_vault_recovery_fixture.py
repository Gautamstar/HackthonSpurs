"""Disposable local infrastructure for the protected-original and PostgreSQL recovery test."""
import base64
import hashlib
import io
import json
import os
from pathlib import Path
import secrets
import shutil
import subprocess
import tarfile
import time
from uuid import uuid4

ROOT = Path(__file__).resolve().parents[2]
LEGACY = ('"__EFMigrationsHistory"', "document_jobs", "candidate_review_sources",
          "candidate_review_decisions", "private_product_lines", "private_product_links", "private_product_reliance")
OBSERVATIONS = ("document_observation_runs", "document_observation_rows", "document_observation_fields")
BUCKET_TOOL = """import base64, json, sys, boto3
s = boto3.client("s3", endpoint_url="https://protected-objects:5000", region_name="us-east-1",
                 aws_access_key_id="fixture-access", aws_secret_access_key="fixture-secret",
                 verify="/recovery-tls/ca.crt")
b = "recovery-fixture"
mode = sys.argv[1]
if mode == "create":
    s.create_bucket(Bucket=b)
elif mode == "snapshot":
    data = {}
    for page in s.get_paginator("list_objects_v2").paginate(Bucket=b):
        for item in page.get("Contents", []):
            key = item["Key"]
            data[key] = base64.b64encode(s.get_object(Bucket=b, Key=key)["Body"].read()).decode()
    print(json.dumps(data, sort_keys=True))
elif mode == "restore":
    for key, value in json.load(sys.stdin).items():
        s.put_object(Bucket=b, Key=key, Body=base64.b64decode(value))
"""


def local_docker():
    """Bind Docker to a local named pipe or Unix socket; never target a remote engine."""
    env = {k: v for k, v in os.environ.items() if k.upper() not in {"DOCKER_HOST", "DOCKER_TLS_VERIFY", "DOCKER_CERT_PATH"}}
    context = subprocess.check_output(["docker", "context", "show"], env=env, text=True).strip()
    cmd = ["docker", "--context", context]
    endpoint = subprocess.check_output([*cmd, "context", "inspect", "--format", "{{.Endpoints.docker.Host}}", context],
                                       env=env, text=True).strip()
    if not endpoint.startswith(("npipe://", "unix://")):
        raise RuntimeError("Recovery rehearsal requires a local Docker context")
    return cmd, env


def prepare_scratch(scratch, prior):
    """Generate a short-lived test TLS certificate and export only the prior commit's Docker sources."""
    openssl = shutil.which("openssl")
    git_openssl = Path(os.environ.get("ProgramFiles", "")) / "Git/usr/bin/openssl.exe"
    openssl = openssl or (str(git_openssl) if git_openssl.is_file() else None)
    if not openssl:
        raise RuntimeError("An OpenSSL executable is required for disposable test TLS")
    server = scratch / "server"
    (scratch / "ca").mkdir()
    server.mkdir()
    subprocess.run([openssl, "req", "-new", "-newkey", "rsa:2048", "-nodes", "-x509", "-days", "1",
                    "-subj", "/CN=protected-objects", "-addext", "subjectAltName=DNS:protected-objects",
                    "-keyout", str(server / "server.key"), "-out", str(server / "ca.crt")],
                   check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    shutil.copyfile(server / "ca.crt", scratch / "ca/ca.crt")
    archive = subprocess.check_output(["git", "archive", prior, ".dockerignore", "backend"], cwd=ROOT)
    with tarfile.open(fileobj=io.BytesIO(archive), mode="r:") as tar:
        tar.extractall(scratch / "prior", filter="data")
    overlay = scratch / "prior.json"
    overlay.write_text(json.dumps({"services": {name: {"build": {"context": str(scratch / "prior")}}
                                               for name in ("api", "workbook-worker")}}), encoding="utf-8")
    return overlay


class RecoveryStack:
    def __init__(self, scratch, password, subnet=None):
        """Create a unique isolated project using scratch TLS, a fresh admin password and optional local subnet."""
        docker, env = local_docker()
        name = "spurs-recover-" + uuid4().hex[:12]
        self.compose = [*docker, "compose", "-p", name, "-f", "compose.yaml",
                        "-f", "tests/integration/compose.recovery-test.yaml"]
        self.env = {k: v for k, v in env.items() if not k.upper().startswith(
            ("AUTH", "COMPOSE_", "POSTGRES_", "SPUR_", "AWS_", "S3_", "ORIGINAL", "DATABASE_URL", "RECOVERY_"))}
        self.env.update(COMPOSE_DISABLE_ENV_FILE="1", RECOVERY_TLS_DIR=scratch.as_posix(),
                        POSTGRES_PASSWORD=secrets.token_hex(24), API_PORT="0", Auth__DemoSeedEnabled="false",
                        Auth__BootstrapUsername="qa-restore", Auth__BootstrapPassword=password)
        if subnet:
            self.compose.extend(("-f", "compose.subnet.yaml"))
            self.env["SPURS_SUBNET"] = subnet

    def run(self, *args, prior=None, capture=False, stdin=None):
        """Run a command only in this project; optionally use the prior image overlay or capture stdout."""
        command = [*self.compose, *(["-f", str(prior)] if prior else []), *args]
        return subprocess.run(command, cwd=ROOT, env=self.env, text=True, check=True, input=stdin,
                              stdout=subprocess.PIPE if capture else None).stdout

    def sql(self, query):
        """Execute a test-only query against the disposable local database and return scalar text."""
        return self.run("exec", "-T", "postgres", "psql", "-XAtq", "-v", "ON_ERROR_STOP=1", "-U", "documents",
                        "-d", "documents", capture=True, stdin=query).strip()

    def bucket(self, mode, data=None):
        """Run the TLS S3 client in the disposable object service; optionally restore its synthetic data."""
        return self.run("exec", "-T", "protected-objects", "python", "-c", BUCKET_TOOL, mode,
                        capture=True, stdin=data).strip()

    def start_storage(self):
        """Start only empty database and protected object emulator and initialize its private bucket."""
        self.run("up", "--build", "-d", "--wait", "postgres", "protected-objects")
        for _ in range(20):
            try:
                self.bucket("create")
                return
            except subprocess.CalledProcessError:
                time.sleep(.5)
        raise RuntimeError("Local HTTPS object emulator did not become ready")

    def start_api(self, *more, prior=None):
        """Build and replace only the intended API/worker processes and return the loopback API URL."""
        self.run("up", "--no-deps", "--build", "--force-recreate", "-d", "--wait", "api", *more, prior=prior)
        return self.api_url()

    def api_url(self):
        """Resolve the current loopback URL even if Docker reassigned an ephemeral port on restart."""
        port = self.run("port", "api", "8080", capture=True).strip()
        if not port.startswith("127.0.0.1:"):
            raise RuntimeError("Expected a loopback test port")
        return "http://" + port

    def counts(self, tables):
        """Return row counts and SHA-256 of sorted canonical SQL rows for the listed known tables."""
        assert all(t in LEGACY + OBSERVATIONS for t in tables)
        statement = " UNION ALL ".join(
            f"""SELECT '{t.strip('"')}', count(*)::text || ':' ||
                encode(sha256(convert_to(coalesce(string_agg(v, E'\\n' ORDER BY v COLLATE "C"),''),'UTF8')),'hex')
                FROM (SELECT to_jsonb(r)::text v FROM {t} r) rows""" for t in tables)
        return dict(line.split("|", 1) for line in self.sql(statement + ";").splitlines())

    def expected_objects(self):
        """Return expected opaque object keys, sizes and digests for all local receipts."""
        rows = self.sql('''SELECT replace("Id"::text,'-',''), "ByteCount", lower("Sha256") FROM document_jobs;''')
        return {"originals/" + key + ".original": (int(size), digest)
                for key, size, digest in (line.split("|") for line in rows.splitlines())}

    def backup(self, archive):
        """Write a custom-format database backup into archive using the local container's matching tools."""
        self.run("exec", "-T", "postgres", "pg_dump", "-U", "documents", "-d", "documents", "-Fc",
                 "-f", "/tmp/recovery-fixture.dump")
        self.run("cp", "postgres:/tmp/recovery-fixture.dump", str(archive))

    def restore(self, archive):
        """Restore archive into this freshly initialized database, without owner or ACL rewrites on source."""
        self.run("cp", str(archive), "postgres:/tmp/recovery-fixture.dump")
        self.run("exec", "-T", "postgres", "pg_restore", "-U", "documents", "-d", "documents",
                 "--exit-on-error", "--single-transaction", "--no-owner", "--no-acl", "/tmp/recovery-fixture.dump")


def object_digests(archive):
    """Return lengths and SHA-256 values without emitting archive bytes or keys on stdout."""
    return {key: (len(data), hashlib.sha256(data).hexdigest())
            for key, value in json.loads(archive).items() for data in (base64.b64decode(value, validate=True),)}
