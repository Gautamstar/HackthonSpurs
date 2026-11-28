# Optional private S3 copy of new originals

The local originals volume remains the source for document processing and OCR. An authenticated upload still returns its local receipt; that receipt **does not** confirm an S3 copy. With the overlay enabled, admission records one pending copy in the same database transaction as the accepted document. A separate worker verifies the local size and SHA-256, then writes the original bytes using a deterministic opaque key: `originals/<document UUID without hyphens>.original`. The client filename, user identity, OCR output and translation preference are not included. Previously accepted files, rejected uploads and idempotent replays are not enqueued.

## Enable on an authorized workspace

1. Confirm that the operator is authorized to copy **all newly accepted originals** to this particular destination. Inform workspace users, agree on retention and residency, and use a dedicated private bucket under your control. This is a second copy, not a backup of the database or a restore workflow.
2. Provision the bucket outside the application. Block public access, enforce encryption at rest, and grant the worker only `s3:PutObject` on `arn:aws:s3:::<bucket>/originals/*`. Do not grant bucket listing, object reads, delete or ACL changes. A customer-managed encryption key may require separate, narrowly scoped key permissions. The app does not create buckets, generate download URLs or expose S3 in the UI.
3. Set the variables listed in the [example environment](../.env.example) privately on the host. Use an HTTPS endpoint origin (no path, query or user info), a dedicated bucket using lowercase letters, digits and hyphens, its signing region and write-only credentials. A session token is supported. The provider must support path-style, signed S3 PutObject requests with SHA-256. The application uses the AWS SDK for signing, TLS and checksum transport rather than implementing these itself.
4. Apply the overlay to the **same Compose project, base file, volumes and other overlays you already use**. Preserve the same `-p`/environment file options, if any. For the full stack, for example:

   ```sh
   docker compose -f compose.full.yaml -f compose.s3.yaml config --quiet
   docker compose -f compose.full.yaml -f compose.s3.yaml up -d --build
   ```

   For the API-only stack use `compose.yaml` instead of `compose.full.yaml`. Without the overlay no new mirror jobs are created. Only the mirror service receives S3 credentials. Avoid printing the expanded Compose environment or committing credentials.

## Observe, pause and disable

Inspect counts in the workspace database (no document contents or names):

```sql
SELECT count(*) FILTER (WHERE copied_at IS NULL) AS pending,
       count(*) FILTER (WHERE copied_at IS NOT NULL) AS copied
FROM original_mirror_jobs;
```

If S3 is unavailable, uploads and OCR continue locally. Failed or interrupted copies remain pending across restarts; retries back off to five minutes. A changed local file is not sent. Each retry writes the same bytes to the same key; bucket versioning can retain more than one identical version if an acknowledgment is lost. Repeated pending work warrants checking the endpoint, credentials, bucket policy and integrity of the local source.

To suspend writes, stop `original-mirror` using the overlay. To stop enqueuing uploads too, recreate the API with the original base configuration, **without** the S3 overlay. Do not remove volumes. Pending rows are retained; re-enabling resumes them. Do not change the authorized destination while there are pending rows. Disabling the feature does not remove remote objects; apply the bucket owner's retention policy separately.

## Verify without a cloud account

From the repository root run `python -B tests/integration/test_s3_mirror.py`. This starts an isolated Compose project with PostgreSQL, the API, the mirror worker and a local Moto S3 emulator. Only synthetic fixtures and disposable credentials are used. No real cloud access or provider IAM behavior is implied by this test.
