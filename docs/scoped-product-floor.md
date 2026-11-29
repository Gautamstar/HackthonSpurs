# Scoped product read compatibility floor

This page describes the original V1 expand/read rehearsal. Do not restore
that historical binary onto a database with scoped proof actions. Use the
separately verified V1b floor in [exact scoped proof cases](scoped-proof-actions.md);
the original V1 does not fence an independently reviewed cross-origin
contradiction after an earlier scoped reliance.

The `20261129110000_ScopedProductReadFloor` migration adds a private scope table,
a nullable line-to-scope and physical-row binding, and standby partial uniqueness
indexes. It keeps the existing global product/line unique constraint. It does
not backfill, adopt, or rename any line. No scoped writer or switch is supplied
by this release. The existing payload bytes, assertion IDs, recorded links,
review decisions and reliance events stay unchanged.

This page describes V1, not authorization to enable V2. The later
[guarded proof case API](product-proof.md#guarded-version-pinned-proof-cases)
adds distinct case actions and a separately gated switch. Historical V1 can
read an unconflicted renewal lineage; it does not provide the V2 case endpoint.
**Do not promote or switch using historical V1 as the rollback target.**
A later correction to another physically distinct origin on the same scope can
leave old reliance apparently current. The archival rehearsal below did not
cover that state. A replacement read-compatible floor must show zero
documented credit on the already contradictory populated clone, preserve
every decision, and agree with the corrected writer before a shared switch.

## Read and authority boundary

- The storage adapter hydrates scope metadata outside the legacy line payload.
  A current pin must identify the exact receipt, observation generation,
  verified result fingerprint, published physical row, and printed product
  and revision. Scope metadata alone cannot make a line active. The read still
  needs its scoped native workbook and reviewed identity.
- The tracker only includes one independently located input and at most one
  independently valid recorded baseline on that exact physical row. Duplicate
  printed line identities or a legacy/scoped collision on the same row leave
  origin unknown rather than selecting a first match. Other receipts and
  revisions cannot inherit its proof. Applicability uses the same scope
  boundary and never turns a suggestive match into a recorded use.
- The unqualified legacy line listing remains legacy-only. Authorized exact-ID
  detail and history can inspect either shape. Legacy writes never lock a
  scoped target, replay another scope's operation, or create a legacy workbook
  shadow on the same receipt/product/line. Global HS-only part uniqueness
  still considers **all** registered lines, including scoped ones.
- A bound scope is necessary, not evidence. Existing assertion-version,
  reviewed-origin, certificate-period and reliance checks remain in force.

## Expand and rollback rehearsal

Run `python -B tests/integration/test_scoped_product_read_floor.py` in an
isolated worktree with Docker. Set `SPURS_TEST_SUBNET` to an unused private
subnet when needed. The test builds the real predecessor from the fixed Git
object, admits invented workbook and declaration originals, records an
explicit reviewed link and reliance decision, and expands the populated
database with the current API. It returns to the old image only while no
scoped records exist, confirms legacy replay and unchanged old evidence, then
reuses the exact V1 image on **modeled** future records.

That model removes the global index fence and seeds scoped records only
inside its disposable database. It is not a production migration or a V2
writer. It tests different receipts/revisions sharing a line, a duplicate
binding on the same physical row, a stale fingerprint, historic reads and
the write refusals. If `SPURS_RETAIN_SCOPE_FLOOR=1`, the test records the
exact tested API image ID and source manifest under ignored `.local/`.
Compose cleanup may remove a local tag. To retain the binary after a run, use
the recorded image ID, tag it independently and save it with `docker image save`.
Hash the archive and record the hash alongside the manifest; do not retain
test volumes or originals. Run the independent version-pinned history
regression against the same image.

Do not change main, apply the switch, or use a pre-floor binary once scoped
writes exist. The later authorized switch must preserve all pins, records
and history, drain V0 proof readers and prebind a tested rollback artifact.
Return to compatible binaries without dropping this migration or restoring
over newer authorized evidence. A backup/object recovery or staging release
requires its own rehearsal and approval.
