"""Exercise real admission and durable retries against an isolated local S3 protocol emulator."""
import hashlib
import os
import time
import unittest
import uuid

import test_document_api as api


def emulator(script):
    """Run a verification-only client inside Moto; script can inspect this disposable bucket only."""
    setup = """import boto3
s=boto3.client('s3', endpoint_url='http://127.0.0.1:5000', region_name='us-east-1',
               aws_access_key_id='testing', aws_secret_access_key='testing')
bucket='mirror-fixture'
"""
    return api.compose("exec", "-T", "s3-test", "python", "-", stdin=setup + script, capture=True).strip()


def eventually(query, expected, seconds=60):
    """Poll disposable SQL query until its scalar value matches expected or seconds expire."""
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        if api.sql(query) == expected:
            return
        time.sleep(.5)
    raise AssertionError("The expected mirror transition did not complete")


class S3Mirror(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Isolate admission and mirroring from reading workers so the CSV stays queued."""
        previous = api.ENV.copy()
        cls.addClassCleanup(api.ENV.update, previous)
        cls.addClassCleanup(api.ENV.clear)
        cls.addClassCleanup(api.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
        api.compose("up", "--build", "-d", "--wait", "api")
        api.DocumentsAPI.ready()
        key = str(uuid.uuid4())
        status, _, receipt = api.DocumentsAPI().upload(key)
        if status != 202 or api.sql("SELECT count(*) FROM original_mirror_jobs") != "0":
            raise AssertionError("Unexpected mirroring before opt-in")
        cls.previous = (key, receipt)
        api.ENV.update(COMPOSE_FILE=os.pathsep.join([api.ENV["COMPOSE_FILE"], "compose.s3.yaml",
                           "tests/integration/compose.s3-test.yaml"]),
                       S3_MIRROR_ENDPOINT="http://s3-test:5000", S3_MIRROR_BUCKET="mirror-fixture",
                       S3_MIRROR_REGION="us-east-1", S3_MIRROR_ACCESS_KEY_ID="testing",
                       S3_MIRROR_SECRET_ACCESS_KEY="testing")
        api.compose("up", "--build", "-d", "--wait", "api", "original-mirror", "s3-test")
        api.DocumentsAPI.ready()

    def test_private_retry_after_restart_and_idempotency(self):
        """Recover after a missing bucket and restart; verify bytes, deterministic key and no backfill."""
        client = api.DocumentsAPI()
        self.assertEqual(client.upload(self.previous[0])[2], self.previous[1])
        self.assertEqual(api.sql("SELECT count(*) FROM original_mirror_jobs"), "0")
        key = str(uuid.uuid4())
        status, _, receipt = client.upload(key, name="private-fixture-name.csv")
        self.assertEqual(status, 202)
        identifier = uuid.UUID(receipt["id"])
        job = f"FROM original_mirror_jobs WHERE document_id='{identifier}'"
        eventually("SELECT attempts>0 AND lease_token IS NULL AND copied_at IS NULL " + job, "t")
        self.assertEqual(client.http("/api/documents/" + str(identifier))[2]["state"], "Queued")
        self.assertEqual(client.upload(key)[2], receipt)
        self.assertEqual(client.upload(key, api.CSV + b"other,row\n")[0], 409)
        self.assertEqual(client.upload(data=b"")[0], 400)
        self.assertEqual(api.sql("SELECT count(*) FROM original_mirror_jobs"), "1")
        api.compose("stop", "original-mirror")
        emulator("s.create_bucket(Bucket=bucket)")
        api.compose("start", "original-mirror")
        eventually("SELECT copied_at IS NOT NULL AND attempts>=2 " + job, "t")
        object_key = "originals/" + identifier.hex + ".original"
        self.assertEqual(emulator("print([o['Key'] for o in s.list_objects_v2(Bucket=bucket)['Contents']])"),
                         repr([object_key]))
        digest = emulator(f"import hashlib; print(hashlib.sha256(s.get_object(Bucket=bucket, Key='{object_key}')['Body'].read()).hexdigest())")
        self.assertEqual(digest, hashlib.sha256(api.CSV).hexdigest())
        local = api.compose("exec", "-T", "api", "sha256sum", "/data/originals/" + identifier.hex + ".original", capture=True)
        self.assertEqual(local.split()[0], digest)
        self.assertEqual(client.http("/api/documents/" + str(identifier))[2]["state"], "Queued")

        self.verify_corrupted_original_is_not_sent(client, object_key)

    def verify_corrupted_original_is_not_sent(self, client, existing_key):
        """Simulate same-length local corruption in this disposable volume; do not send the wrong bytes."""
        api.compose("stop", "original-mirror")
        status, _, receipt = client.upload()
        self.assertEqual(status, 202)
        identifier = uuid.UUID(receipt["id"])
        path = "/data/originals/" + identifier.hex + ".original"
        api.compose("exec", "-T", "api", "tee", path, stdin="x" * len(api.CSV), capture=True)
        api.compose("start", "original-mirror")
        eventually(f"SELECT attempts>0 AND lease_token IS NULL AND copied_at IS NULL "
                   f"FROM original_mirror_jobs WHERE document_id='{identifier}'", "t")
        self.assertEqual(emulator("print([o['Key'] for o in s.list_objects_v2(Bucket=bucket)['Contents']])"),
                         repr([existing_key]))


if __name__ == "__main__":
    unittest.main(verbosity=2)
