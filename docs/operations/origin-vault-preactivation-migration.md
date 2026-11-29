# Origin Vault: legacy pre-activation migration rehearsal

This local regression is **not an approved production or staging procedure**.
It exercises the S2 index transaction against the populated, pinned S1 source
`993f9ef3fe507d7f13199df88b7891ad0e2f4ff6`. The exact reviewed product
history for this profile is a ten-migration prefix plus, in order,
`20261129100100_ApplicabilityIndexes`, `20261129110000_ScopedProductReadFloor`,
`20261129111000_WorkContinuation`, and `20261129113000_ScopedProofActionsExpand`.
Change that test oracle only after independent review of a new migration.
An unknown, missing or reordered entry is a failure, not a tolerated suffix.

- Seed two invented originals through the real protected-object adapter and
  local worker; retain their digests, observation locators, explicit reviewed
  link and legacy authority history. No public or external OCR service is used.
- Acquire a conflicting writer lock on the second index target. The real
  migrator must report SQLSTATE `55P03`; the first and second indexes must
  both roll back, and the original exact history and schema must remain.
  Release only the synthetic transaction and restart the real candidate.
- Require all four reviewed entries, the valid and ready expansion indexes,
  the three expected nullable columns and empty new scope, switch, action
  and continuation tables with the legacy uniqueness fence still present.
  Hash every original column, including old nulls; compare named new columns
  separately and require they are null. Do not normalize arbitrary nulls away.
  Inspect the two S2 index definitions and structured single-key plans. On this
  tiny fixture the reverse lookup may select the later exact-parent constraint
  index if it still applies the actual source-document index condition. A
  distinct ordered two-key probe must use the dedicated reverse index without
  a separate sort. These controlled eligibility probes change planner settings
  locally, not DDL, and do not measure real workload cost or hosted lock budgets.
- Re-enter S1 on that same expanded synthetic schema **only before scoped
  activation**, without a schema Down. Compare the old reader's original
  responses, citations, pinned review versions, coverage, object digests and
  role denials; no migration is removed.

Offline oracle negatives:
`python -B tests/integration/applicability_migration_checks.py -v`.
With the principal's fixture slot, run
`python -X utf8 -B tests/integration/test_applicability_migration.py -v` via
the canonical serialized candidate runner, using only an unused private
fixture subnet and exact revision. This test does not restore a backup or
authorize any switch.

**S1 is not a rollback target for populated scoped proof.** That case
requires the separately tested exact archived V1b and its contradictory
history evidence in [scoped proof actions](../scoped-proof-actions.md).
Do not apply `Down` or restore over newer evidence; hosted lock limits and
paired database/private-original recovery require independent proof.
