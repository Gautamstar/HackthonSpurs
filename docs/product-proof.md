# Private product evidence and source decisions

Review answers “what does this particular source say?” Products answers a different question:
“which reviewed sources address this reference line, do they agree, and which one did we rely on?”
Neither an extraction, a matching country nor an HS suggestion is a customs determination.

## Walk through one line

1. Open **Documents** as an administrator and submit two synthetic native workbooks locally.
   Give each workbook an explicit header and one row with Product, Line, Part, Lot, Supplier ID
   and HS code. Use the same identifiers but different HS values. Wait for both readings to complete.
2. Open **Review** in a fresh browser session. Use the workspace inventory, not a copied ID.
   Accept or correct the identifying values and HS field on each row. Keep the literal cell,
   original excerpt, accepted/corrected value, actor and time distinct.
3. Open **Products**. Establish a private reference line from a reviewed native workbook row
   or explicitly enter an administrator-authorized baseline and its rationale. Link the reviewed
   source rows to that reference. Uploading a file or accepting a field alone is not a product link.
4. Inspect the differences: the baseline is shown separately from each cited source. Open both
   citations. Choose a source for that field, or leave the disagreement unresolved, recording why.
   Another signed-in reader can reopen the decision but cannot make one. For a historical
   source selection, the marked assertion is the one chosen at that version, not the current head.
5. Change a review used in the comparison. The former decision remains historical; an old
   decision must not settle a new comparison. No action edits the original or publishes to buyers.

## Rules and boundaries

### A private material-value tracker

From **Products → Open value tracker**, choose the engineering workbook and (optionally) a separate costing workbook,
then select the exact printed product and revision. Original costs are **reported BOM values**: they do not certify origin.
Coverage uses comparable extended material values per finished unit. Known-origin coverage includes both regional and
non-regional evidence; the regional share counts only supported regional inputs. Missing material value, mixed currency
or an incomplete block rules out a complete denominator. The standard finished-unit cost is shown separately, never
substituted for material cost. A printed HS is a purchasing suggestion: inspect the cited header/cell and review its
basis as a component rather than assigning a finished-goods classification.

From an existing scope, the tracker lists every material in the original BOM order, with its supplier and lot,
reported extended cost and basis, documentary status, and an exact investigation action. **Inspect material evidence**
opens the published row and keeps recorded links distinct from possible matches. If the exact row is unavailable
or more than one published row matches, use **Inspect BOM details** to see the original cells instead. No candidate
is reviewed or linked by opening it. **Back to value tracker** or browser Back restores the selected BOM/revision,
optional costing and saved web citation, and the original control when that publication is still available. If the
priority changes, the previous material's table action is restored, not the new priority.

The date used to evaluate origin validity and the printed/cited BOM material cost date are independent. An unread or
ambiguous cost date stays unknown. A readable cost subtotal is not documented origin; unavailable comparisons are never
treated as zero or used to choose a priority. Zero-cost materials with unknown origin remain in the table even when
all positive material value is documented.

1. Review the BOM product, line, part and supplier, then create a workbook-backed reference for that physical input.
2. Link independent reviewed source evidence on the product line. For the narrow single-goods blanket certificate
   option the **local PDF reader** must reconstruct a physical part/country row and locate the explicit certificate
   designation, exporter/producer issuing company, coverage period and goods heading on the same page. Review all
   six fields. A review may reconcile a legal issuer with the printed BOM short name; an unrelated issuer, a lot-limited
   baseline, a future/expired or draft certificate, an unbound source or a part-only match cannot establish origin here.
   The optional association proves **declared origin only**, not HS or manufacturing origin. Retraction removes the value
   from its supported bucket. Other layouts or unsupported certificates stay unproven, not zero-valued.
3. Reopen the tracker from its private link. Open a cost cell and a reviewed origin citation. Prioritize missing evidence
   by comparable material value; in a fresh authenticated session verify that the same inputs and decisions are visible.
4. Optionally select **Choose a saved website capture**. Upload a dated, attributable PDF capture or explicitly
   labelled excerpt with separate printed lines `Source URL: https://…` and `Captured: YYYY-MM-DD` on the cited
   page. Select the literal claim to include its receipt/line coordinate in this private tracker link. The URL and
   date are shown as transcribed, not fetched or independently authenticated. A saved fragment needs exactly one
   source and one valid calendar date; contradictory or malformed extra markers are not selectable as quotes.
   Distinguish equal quotes by their capture date, host, page, excerpt and line. Website selections are link-specific,
   not product decisions; marketing claims never enter either numerator. Do not put quotes or client names into the URL.

Tracker coverage additionally checks the exact assertion IDs and review versions recorded with each
source link. A later reviewed claim that was not selected, a reapproval of the same text at a new
version, or a newly approved qualification field does not expand or revive that authorization.
A bound legacy header can qualify a row only when its current approval was already recorded
strictly before the link was created; equal timestamps do not establish causal order. Raw contradictions remain visible: a changed previously selected
country cannot silently settle a conflict in favor of a different source.

In Product detail, `eligibleForReliance` describes whether a **new explicit Product decision** can
use the current comparison, not whether its original link authorizes tracker origin coverage.
`trackerOriginAuthorizations` reports the current authorization candidate and restriction keyed by
link ID, assertion ID and review version. Eligibility is necessary but not sufficient for credit:
the selected BOM/revision, independent source boundary and unresolved conflicts still matter.
A new Product reliance decision may choose only the comparison's current operands; it does not
renew the tracker pins. Retrying the same operation does not replace them, and a new duplicate
link to the same source remains a conflict. Existing historical decisions and links are retained.

This tracker is not a statutory regional value content calculation or a trade eligibility decision.
An unselected revision is never assumed current. Legacy creation retains the unqualified
product/line identity. Only an enabled, authorized [scoped case action](#guarded-version-pinned-proof-cases)
can establish a distinct baseline for the same line in a different exact BOM receipt/revision.
The tracker never carries an older revision's evidence forward.

- Identify a physical row inside its own receipt: a native sheet, contiguous header block and row,
  or an unambiguous OCR table header and row within one physical page fragment. Page-wide proximity
  does not join identifiers. Match reviewed product + line + part **or** reviewed part + lot +
  supplier. Known conflicting identifiers prevent linking even if a request omits them.
  A separate administrator opt-in, `uniquePartHsOnly: true`, allows only **six-digit HS**
  comparisons when the OCR row contains exactly one reviewed part and one reviewed HS, but
  no product/line/lot/supplier identifiers. Both assertion IDs and their current versions must
  be submitted. The target must have no lot/supplier and its part must be unique across the
  workspace (case variants count as duplicates). Creating another reference with the same part
  or withdrawing approval makes the link inactive. This is not a shortcut for origin proof:
  no origin assertion from a classification-only link contributes to Products.
- Use the latest accepted/corrected assertions. Keep distinct code bases and declared versus
  manufacturing origin separate. Ignore formatting punctuation when comparing HS digits; do not
  treat a component code as a finished-good classification. A pending or rejected assertion
  is not corroboration. Linkage never changes the immutable reference.
- A manual baseline is a comparison reference, not documentary evidence. It can match or
  disagree with a linked source, but `keep_baseline` requires a still-active baseline value
  backed by a cited review. Without one, choose an eligible linked source or leave the decision
  unresolved. This does not remove past decisions from the audit trail.
- An origin statement can be visible and disagree without being eligible to support origin.
  For an origin certificate, Review proposes the document type and separates the start and end
  of an explicit coverage period. Each proposal has its own review, version and source citation.
  Explicit type labels and standalone title aliases such as “Origin Certificate” and
  “Certification of Origin” denote the same certificate. A recognized draft is not an
  issued certificate: reviewing its dates or HS cannot make it documentary proof.
  A printed issue or signature date is not a coverage start or an expiry. Products requires
  an active link and approved, attributable type **and both endpoints**. It evaluates the interval
  inclusively against the server's current UTC date on each request, including attempts to rely
  on a source. A pending, withdrawn, ambiguous, not-yet-current or expired certificate is not
  proof. A historic reliance decision is preserved without authorizing a new one.
  This rule also applies to the certificate's HS claim, not to unrelated invoices or orders.
  A certificate that is in force does not supply a missing country or expand a classification-only
  link into origin evidence. Supplier declarations retain their separate type/expiry policy.
- Bounded OCR extraction accepts only defensible tabular structure, not every layout that looks
  like a table to a human. The evidence cites literal row and header on the stored page.
  The offline PDF reader stores word rectangles in rendered-page pixels alongside untouched
  OCR text. For otherwise unstructured pages, the extractor uses unambiguous headings,
  physical alignment and an identifying cell; it does not copy codes into empty or adjacent
  rows. With `rowContext.geometry: true`, the header and row are one-based *visual* line
  ordinals within the fragment, not offsets into the raw transcript. Citations retain literals
  from the cell, heading and identifying anchor. If the reader supplies neither usable boxes
  nor delimited rows, correct OCR tokens alone still do not establish a product conflict.
  An empty queue does not mean that the sources agree.
  Native workbooks cite actual cells. Do not invent geometry or recalculate spreadsheets.
  On a recognized released engineering BOM without a Product column, Review may propose
  the product explicitly printed in the sheet title. Its citation is the real title and
  the original line/part cells of the same physical input. The sheet name alone is not
  evidence, and the product, line and part still require separate review decisions.
  Additive extraction does not renumber existing candidate identities. If its budget is exhausted,
  an explicit omission flag distinguishes a legacy-only projection from a complete extraction.
- The authenticated receipt collection returns metadata, not original names, transcripts,
  secret storage keys or excerpts. Private product evidence and decisions do not use the fixture
  store, localStorage, public QR, passport, semantic search or an external provider.

## Guarded version-pinned proof cases

Use the [exact-case API](api/README.md#guarded-exact-proof-cases) to inspect a native BOM
material and, optionally, a specific declaration observation. The effective identity includes
the BOM receipt, publication generation, result fingerprint, physical row, product and revision.
The case pairs each original candidate citation with its current review ID, version and effective
value. Approval records what the source says; it does not associate a second receipt.

An administrator first establishes that exact scoped baseline (or explicitly adopts the one
matching its exact legacy row), then names current approved source pins to link one qualified
independent row. Linking requires reviewed identity, one supported country, applicable document
qualification and current pinned review versions. V2 records the necessary detached qualification
pins separately from the physical row; it does not accept the legacy blanket or unique-part HS
options. Selecting a currently eligible link and exact assertion for one comparison is another
explicit, versioned reliance action. None of these steps edits the original or groups reviews.

If an old link's review pins change, inspect the quote and compare the new review heads. Only
an explicit renewal of the current stale leaf appends a successor with a `renewedFrom` reference.
It does not rewrite a parent, relabel earlier decisions or choose a reliance action. A replay of
the same authorized operation returns its original receipt, even after that successor has been
superseded. The case response exposes recent action/reason/actor history plus the existing
comparison audit data; it does not elevate provisional observations or resolve an unknown origin.

The [V1 compatibility floor](scoped-product-floor.md) preserves scoped reads and refuses legacy
writes to scoped targets. V2's `20261129113000_ScopedProofActionsExpand` additively supplies action
and renewal storage. V2 POST additionally needs `ProductProof:ScopedWritesEnabled=true` and a
separately authorized database switch record with the expected old constraint fences removed.
Neither boot nor the migration runs [the operator switch](../deploy/scoped-proof-switch.sql).
Before any shared switch, drain older V0 proof readers, rehearse backup/restore of database and
private originals, and bind an exact replacement rollback artifact independently tested on contradictory origins (historical V1 is insufficient). Keep newer
tables, links, pins and decisions when rolling back binaries; V1 does not serve the V2 case route.
Local synthetic evidence does not authorize a shared switch or staging release.

## Validate and roll back safely

The authenticated collection is `GET /api/documents`. Product lines live under
`/api/product-lines`: list by offset/limit, create a baseline, read `/{id}`, add a source with
`POST /{id}/links`, and record a decision with `POST /{id}/reliance`. Detail shows recent
decisions; `GET /{id}/history?field=suggestedHs&afterVersion=0&limit=20` pages the full
audit trail in ascending order. All mutations require the authenticated administrator and
workspace request marker. Retry an uncertain mutation with precisely the same operation ID and
payload; reload and reconsider on a stale comparison, rather than increasing its version blindly.

From the repository root, run `python -B tests/integration/test_product_proof.py -v` with Docker
and Python Playwright/Chromium. It builds a unique local Compose project with private ephemeral
volumes, loopback gateway and native XLSX worker. Set `SPURS_BROWSER_CHANNEL` or
`SPURS_TEST_SUBNET` if a system browser or an unused Docker subnet is required.
Run the Application checks, OpenAPI contract, backend resource/size checks and frontend lint/build.
This synthetic workflow does not establish accuracy on private scans.

For the guarded V2 flow use `python -B tests/integration/test_explicit_scoped_proof.py -v` with
Docker, PowerShell 7.6 and `SPURS_SCOPE_FLOOR_MANIFEST` pointing to the retained, hash-verified
V1b test image archive manifest, plus the separately pinned source, image and archive digest documented in [scoped proof actions](scoped-proof-actions.md). It checks actual case responses against OpenAPI in the same
synthetic stack, alongside populated-clone rollback and independent tracker/applicability reads.

`python -B tests/integration/test_product_table_proof.py -v` exercises a two-page synthetic
declaration via the real review, comparison and storage APIs. Only the reading result is injected
at the provider boundary. It tests attribution and original-result immutability, not OCR accuracy.

The `20261128192000_PrivateProductProof` migration adds the separate baseline, link and reliance
ledgers without backfilling or altering existing documents or review events. Exercise migrations
on an empty or restored **disposable**
database first. Reverting the app does not require dropping tables; a destructive down migration
would discard product decisions. Keep case originals outside version control. Rehearse private
PDFs separately with independently verified expected rows/citations and explicit authorization
before sending bytes or excerpts to OCR or embedding providers.

### Acceptance record (local worktree on base `a7ce0fd`)

| Check | Observed |
|---|---|
| `python -B tests/integration/test_product_proof.py -v` | Chromium + PostgreSQL + real native worker passed. Both original F2 cells reopened; a reader saw the saved rationale after API restart. Withdrawal invalidated it. The duplicate workbook and wrong lot were refused. Concurrent writes yielded one success and one version conflict; all seven decision versions were retrievable. A new upload did not disturb cursor traversal. |
| `python -B tests/integration/test_product_table_proof.py -v` | Controlled two-page transcription passed: both rows and quotes were retained, and only the first row could use the dated declaration header. No live OCR call. |
| Receipt and UI regressions | Candidate-review PostgreSQL tests 3/3; Documents browser tests 3/3; receipt-review browser tests 5/5; PR24 compatibility browser tests 2/2. Old smoke selectors and a stub that counted GET as upload were corrected; the replay, persistence, warning and worker assertions still run. |
| Contracts and code quality | 122 existing OpenAPI response examples, new schema guards, 10 offline reference tests and backend layout, class-size, resource, locale and copy checks passed. Four actual synthetic HTTP response shapes were also checked against OpenAPI: inventory, review detail, product detail, decision. |
| Builds | Release solution build: zero warnings/errors. Frontend lint and production build passed; Vite warned about a minified chunk over 500 kB. |

Intermediate builds against concurrently edited bindings were superseded by the final clean build.
Mobile packaging is outside this verification; its asset comparer requires built input and
package directories and was not a native build result. This **initial synthetic run** tested no private sponsor case, external
provider, production data, migration on a shared database, push or deployment.

### Offline PDF regression

With Docker, Pillow and the local test prerequisites installed, run
`python -B tests/integration/test_local_pdf_worker.py -v`. It uploads invented PDFs through
the API, then starts the local reader and checks digital, raster-only and empty pages. A
reverse-contrast table must recover its two physical item rows without borrowing the first
row's HS for the empty second row. The optical certificate regression also checks three cited
Review proposals, progressive approval and withdrawal through the live Products API. Indexing
remains inapplicable.
`dotnet run --project tests/application -c Release` checks visual headings, qualified and
ambiguous aliases, original citations, and the opt-in link's approval and uniqueness gates.

For a private replay, use a disposable network without egress. Verify the original digest,
compare the words against the physical row, then query Review and Products at four separate
points: pending; approved but not linked; one approved, linked receipt; and two disagreeing
approved, linked receipts. Start from a reference with no manual HS so the result actually
demonstrates cross-document comparison. Withdraw a review and reopen the historical decision.
Keep inputs, extracted text, screenshots and the resulting audit report outside Git.

### Opt-in test with the real SPUR provider

For layout-aware SPUR publications, Review accepts whole column names such as `HTS` and
an `Item` column containing a part identifier, not a row number. The cited evidence is the
literal data row and its header on the original page. Same-width formatting rules and empty
pipe rows supply no values; free text, inconsistent columns, and duplicate field headings
do not establish a row. A blanket-period label followed immediately by its printed range
cites both lines. If the label and range occupy the two cells of one row, the citation
is that unmodified row. The administrator still has to approve and link the source.

Use a fresh, disposable loopback workspace built from the revision under test, with the web
gateway, API, PostgreSQL, `spur-reader`, and `spur-worker` running. Use the
[SPUR configuration](spur-ocr.md); turn embeddings off and do not start the index worker.
Enable the disposable demo administrator. Provide its password through
`SPURS_LIVE_ADMIN_PASSWORD` in the test process, not on the command line.

Set `SPURS_LIVE_PROOF_URL` to the loopback web gateway (e.g. `http://127.0.0.1:8080`) and
`SPURS_LIVE_OCR_PROOF=1`, then run
`python -B tests/integration/test_live_spur_product_proof.py -v`. A system Chrome install can
be selected with `SPURS_BROWSER_CHANNEL=chrome`. Without the opt-in the test skips.
It submits two generated, one-page PDF tables through **Send to OCR** and may consume provider
credits. A completed transcription alone is not a pass: the test requires cited rows in
Review, no product evidence before approval/linkage, and a visible conflict after both links.
It never takes a customer file as input. Discard the test workspace after the run.
