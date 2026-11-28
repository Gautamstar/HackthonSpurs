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
   Another signed-in reader should be able to reopen the decision but cannot make one.
5. Change a review used in the comparison. The former decision remains historical; an old
   decision must not settle a new comparison. No action edits the original or publishes to buyers.

## Rules and boundaries

- Identify a physical row inside its own receipt: a native sheet, contiguous header block and row,
  or an unambiguous OCR table header and row within one physical page fragment. Page-wide proximity
  does not join identifiers. Match reviewed product + line + part **or** reviewed part + lot +
  supplier. Known conflicting identifiers prevent linking even if a request omits them.
- Use the latest accepted/corrected assertions. Keep distinct code bases and declared versus
  manufacturing origin separate. Ignore formatting punctuation when comparing HS digits; do not
  treat a component code as a finished-good classification. A pending or rejected assertion
  is not corroboration. Linkage never changes the immutable reference.
- An origin statement can be visible and disagree without being eligible to support origin.
  The conservative tracker policy requires reviewed declaration/certificate type and reviewed,
  unexpired validity. A date of issue is not an expiry. Look at the explicit restriction rather
  than treating missing metadata as proof. Evaluation uses the server's UTC date.
- Bounded OCR extraction accepts only defensible tabular structure, not every layout that looks
  like a table to a human. The evidence cites literal row and header on the stored page.
  In particular, a reader can correctly recognize every code yet emit column-major lines with
  no delimiters. Those values may appear in the transcript while Review legitimately returns
  no candidates and Products has no conflict. An empty queue does not mean the sources agree.
  Native workbooks cite actual cells. Do not invent geometry or recalculate spreadsheets.
  Additive extraction does not renumber existing candidate identities. If its budget is exhausted,
  an explicit omission flag distinguishes a legacy-only projection from a complete extraction.
- The authenticated receipt collection returns metadata, not original names, transcripts,
  secret storage keys or excerpts. Private product evidence and decisions do not use the fixture
  store, localStorage, public QR, passport, semantic search or an external provider.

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
package directories and was not a native build result. No private sponsor case, external
provider, production data, migration on a shared database, push or deployment was tested.
