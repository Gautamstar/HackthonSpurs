# Exact scoped proof cases and switch rehearsal

One workspace administrator can explicitly establish, link, renew, or rely on
one physical material row. Reading the case does not create work, suggest a
decision, approve observations, or publish a determination. Use the existing
individual receipt review endpoints to accept, correct or reject a specific
assertion version. A corrected approved value is reported separately from its
original literal and citation.

In the case, **Review** opens one editor next to the exact cited assertion,
including when the claim list is long. The editor receives focus once its read
resolves. Escape, **Close review**, or **Cancel** during a correction returns
to the same claim without saving. A confirmed review refreshes the case and
returns to that claim at its current version. An uncertain save keeps the
editor and its exact retry until the outcome can be checked. Reviewing never
links a source.

## Operands and intent

`GET /api/documents/{id}/proof-case?projectionVersion=<version>&rowKey=<key>`
shows the native receipt, observation generation and original row. Optionally
specify all of `sourceDocumentId`, `sourceProjectionVersion`, `sourceRowKey`
to evaluate one exact opposing row. These optional parameters select what to
inspect, not permission to use it. The case ID is an opaque selector
fingerprint; the server independently resolves it and compares the displayed
digest in each write transaction. Authenticated readers see the same evidence;
only an administrator may POST, and only when the switch and host opt-in are
both present.

- **Establish:** Select the necessary approved native BOM row references. A
  source already selected for comparison is *not* linked by this action. An
  existing exact legacy row must be selected by its actual `legacyLineId`.
  Its line ID, historical evidence, pins, reliance and payload bytes are
  preserved; only the new scope columns and a separate action event are saved.
  A different receipt/revision, ambiguous row or stale baseline is not adopted.
- **Link:** Select an independently reviewed source and its approved assertion
  versions. Known conflicting receipt/product/revision/lot/party or out-of-date
  evidence remains unavailable even if a submitted field omits it. Required
  located qualification claims are explicit; an optional detached observation
  is not a required approval. Legacy specialized blanket/HS rules are unchanged;
  the new link action admits a currently qualified exact documentary origin.
- **Renew:** Explicitly target the exact offered `renewableLinkId`, reselect
  currently approved versions, and provide a new operation ID and reason.
  Renewal appends a child link on the same physical source/fingerprint, leaving
  earlier pins and reasons untouched. Reapproving a literal is not renewal.
  Both applicability directions preserve historical actions while counting at
  most the latest eligible authority. A legacy detached header that has no
  persisted authorization versions cannot be treated as a new renewal trigger.
- **Rely:** Choose `rely_on_source`, `keep_baseline` or `unresolved` on a
  specific comparison digest and expected history version. Source reliance
  selects the exact approved assertion **and** link. This appends a decision,
  independent from reviewing, establishing, linking or renewing.

Every action binds a workspace-wide scoped operation ID, actor, exact
operands, comparison/case digest, ordinary action payload and reason.
Byte-equivalent authorized retry returns the immutable prior operation
reference; changing the meaning or actor for an existing ID is a conflict.
Explicit action history is bounded in the case view and is distinct from
original receipts and review/reliance histories.

## Scoped origin integrity

A later review of a separate cited origin on the linked declaration may
change whether earlier reliance remains valid, even if the earlier cell and
its selected versions did not change. A scoped origin comparison also binds
the opposing linked documentary origin when that claim has a review head,
including rejected heads. Unreviewed cells do not force additional approvals.
Historic decisions and links remain visible on their exact versions. A
reviewed but unselected country never contributes authority. A contradiction
on one physical declaration blocks proof and new reliance from that lineage.
Even after the values agree, an explicit earlier choice on a different basis
cannot become current again without a fresh authorized choice.

## Release boundaries

Normal API boot only expands the private ledgers. It preserves the old
database uniqueness constraints, does not enable the new mutations, and
applies no switch script. The flag `ProductProof:ScopedWritesEnabled` is
false by default; setting it is insufficient until the transactional switch
marker exists and old fences are no longer present.

`deploy/scoped-proof-switch.sql` is an **operator-only**, bounded, forward-only
transition. It verifies replacement indexes before dropping only the superseded
fences. Do not invoke it via normal application boot/deployment, on a shared
database without separate approval, or before proving the exact rollback
floor and draining pre-floor consumers. Reverting code does not undo
expansion or re-add old uniqueness. Pause scoped writes and restore the
independently qualified, exact V1b read-compatible binary, never V0 or
historical V1. V1 cannot safely consume later, contradictory scoped origin
evidence. Keep the [floor verification gate](scoped-product-floor.md) closed
until the populated-clone rehearsal and independent review both pass.
Preserve the same database/objects; restoring backups over later decisions
is not a rollback instruction.

## Reproduce locally

Run `python -B tests/integration/test_explicit_scoped_proof.py` against a fresh
private synthetic Compose project with an unused `SPURS_TEST_SUBNET`. Point
`SPURS_SCOPE_FLOOR_MANIFEST` at the retained V1b manifest and image archive,
and independently set `SPURS_SCOPE_FLOOR_SOURCE` (full commit),
`SPURS_SCOPE_FLOOR_IMAGE` (sha256 image ID) and `SPURS_SCOPE_FLOOR_ARCHIVE_SHA256`.
All four inputs are required; do not derive the expected pins from the file being checked. The test verifies the archive hash,
applies the actual switch solely in its disposable database, exercises each
operator action, clones PostgreSQL and immutable original storage, then runs
the exact archived V1b binary against the populated clone and returns to the
exact V2 binary. No production records/provider calls/staging are part of
this rehearsal. See [the expansion and V1 floor](scoped-product-floor.md).
