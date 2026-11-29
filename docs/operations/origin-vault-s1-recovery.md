# Origin Vault S1 paired recovery rehearsal

**Scope:** local synthetic rehearsal for the additive observation schema at
`30517ebc2875272980897e1c51ccb29a67531ffa`. Prior application and worker:
`fe033524a68dceeb03577f570dce3c2ec7a0bf98`. This is not a hosted backup, staging
authorization, or a complete AC10 verdict.

**Observed:** the complete replay passed. The prior database had nine EF
migrations; PostgreSQL 18.4 and pgvector 0.8.2 matched. Two original objects
were restored byte-for-byte, including the queued CSV which subsequently
processed from the recovered bucket. Restore plus verification was 3.2 s
after the empty target was ready; the scenario was 50.9 s before teardown.
The initial run reached restart but reused the old ephemeral HTTP port; the
passing rerun resolves the current port after restarting.

## Replay

From the candidate worktree, with a local Linux-container Docker context, Compose
and Python 3.12+:

```sh
python -B tests/integration/test_origin_vault_recovery.py -v
```

The test requires a local OpenSSL executable for its ephemeral TLS certificate;
on Windows it can also use the OpenSSL shipped with Git. An optional
`ORIGIN_VAULT_RECOVERY_BASELINE` must resolve to an ancestor before the observation
schema and be review-compatible with this fixture, defaulting to the revision above.
On an exhausted Docker host, set `RECOVERY_SOURCE_SUBNET` and
`RECOVERY_TARGET_SUBNET` to **different unused** private CIDRs. The separate
internal reader networks still use Docker's local address pool.

The script starts two randomly named Compose projects. It does not accept a DB
URL, object URL, credential, Docker TCP/SSH socket, or an existing Compose project.
The API is published only on an ephemeral loopback port. PostgreSQL and both
object endpoints have no published port. Test-only TLS and backup bytes live in
an ignored temporary folder and are cleaned with the two test projects. Do not
copy the generated archive, credentials or raw service logs to Git or shared evidence.

## What it tests

| Step | Evidence required |
|---|---|
| Populate the earlier application | Build API and workbook worker from a tracked prior Git archive. Admit a real synthetic workbook through the production protected-originals adapter; the prior worker reads it from HTTPS object storage. Accept then correct a cited field; preserve original and both decision versions. |
| Additive upgrade | Start the actual candidate API and workbook worker against that populated source. EF adds migration history and the worker backfills a terminal projection. Canonical sorted SQL row SHA-256 fingerprints for legacy jobs, reviews and existing product tables remain identical. Stop the worker; admit a second invented CSV so its original is stored but the job is still queued. |
| Paired checkpoint | Quiesce the source API and reading worker before independent SQL and original-object snapshots. Use container-matched `pg_dump -Fc`; capture the two opaque keys and exact bytes through authenticated S3 HTTPS. Compare each original's byte count and SHA-256 to its receipt. |
| Empty target restore | Verify the new database lacks the application schema and the target bucket is empty. Restore with `pg_restore --exit-on-error --single-transaction --no-owner --no-acl` and restore separate S3 objects by opaque key. Verify exact object bytes, SQL counts/digests for history, jobs, review tables and nonempty observation runs/rows/fields, and matching PostgreSQL and pgvector versions. |
| App-only rollback and restart | Start the prior API on the restored expanded schema. Authenticate and get the identical original reading and review history; protected download stays unavailable. Check startup leaves newer SQL ledgers unchanged. Start current API and workbook worker; the queued CSV must be read from the recovered bucket and receive its own terminal observation. Restart and compare stable ledger digests. Source DB and objects must still match the checkpoint. |

The protected storage integration uses the real `OriginalObjectStore` signing
and HTTPS path. Both isolated endpoints run the already pinned Moto 5.1.11 S3
protocol emulator with synthetic credentials. Neither a local filesystem copy,
an in-process API mock, nor the async mirror stands in for the protected adapter.
Moto is not MinIO or Neon; it does not certify production ACL enforcement,
server-side encryption, branch retention, immutable object versions, or PITR.

## Before staged release

- Repeat with the exact new candidate and the last compatible app. At each revision
  keep the migration history, result, review and projection digest evidence bound
  to that pair. Product tables without fixture mutations are checked for integrity,
  not exercised as a full proof flow. Do not use destructive migration Down.
  If the last compatible app already has the observation schema, update the
  pre-upgrade assertion to check its known migration set and projection versions.
  This runner's unmodified baseline assertion intentionally predates those tables.
- Inspect actual managed extension versions, privilege roles, lock plans, backup
  retention and PostgreSQL/object restore point pairing with an authorized operator.
  Test at an isolated, authorized managed destination before relying on it. This
  runs under a disposable database owner and does not prove least-privilege DDL.
- The measured transfer and restore time is for two small fixtures on this host
  after both destination services are ready. It is not an RTO/RPO or load estimate
  for customer holdings. A separately proven synthetic hosted administrator/reader
  journey and release authority remain obligatory.
