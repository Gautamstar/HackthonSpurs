# Document API · UI handoff

[OpenAPI contract](openapi.json) · [Architecture and demo walkthrough](../ARCHITECTURE.md)

**Status: locally implemented.** Run the [API, PostgreSQL and local readers](../../README.md) or use the invented examples below without a backend. Local XLSX and CSV uploads produce cell evidence; [local PDFs](../../README.md#offline-pdf-tables) produce page-scoped OCR words without a provider. The [optional synthetic Worker profile](../../README.md#run-the-synthetic-worker-demo) reserves its exact demo CSV for a private HTTP reader test. The optional [SPUR overlay](../spur-ocr.md) renders explicitly submitted PDF/Office/text documents for external OCR and accepts PNG/JPEG directly; the same receipt and result routes return the transcription. If a narrowly selected service set omits the required reader, its jobs are not processed by another lane. The OpenAPI file is the source of truth for field names, casing, media types, examples and errors.

## Workspace session

Sign in (`POST /api/auth/login`), then use the same-origin HttpOnly cookie for all document and account requests. Send `X-Workspace-Request: 1` on every POST/PATCH, including login and search. A reader may search, follow a receipt or inspect its review history, but may not upload or save a decision. See [workspace roles and provisioning](../workspace-access.md) and the [schema](openapi.json) for the user-management contract. Treat 401 as an expired/missing session and 403 as a refusal, not a retryable document-processing error. Unauthenticated legacy callers must sign in; document success payloads have not changed.

### Private automation summary

`GET /api/workspace/automation-summary` gives authenticated readers and administrators one workspace-wide,
`Cache-Control: no-store` snapshot. No list filters, per-page totals, or cursor apply. Each admitted receipt
counts once. Replaying an admission or retaining more than one publication generation does not add counts.
The server uses the current observation projection version and the same durable states as the Documents directory.

| Field | What it counts |
|---|---|
| `totalDocuments` | All admitted documents; equals the sum of the five mutually exclusive buckets. |
| `availableDocuments` | The current provisional result is available. |
| `partialDocuments` | The current provisional result is partial. |
| `pendingDocuments` | Queued, processing, awaiting reading, or awaiting the current projection (including a completed technical reading with no current observation run). |
| `unavailableDocuments` | Current unavailable projection, or a failed technical reading without a current observation run. |
| `unclassifiedDocuments` | Current unclassified projection, or any unfamiliar durable status. Such a status is never promoted to available or omitted from the total. |

An empty workspace returns six zeros. A missing or expired session returns 401, and a temporary storage or
database outage returns 503, not six zeros. These counts describe automation progress, not evidence approval,
cost or regional coverage, or a legal determination. The endpoint reads no original files, extracted content,
proof assertions, or case history and starts no work.

### Private work continuation

Use `GET /api/workspace/continuation` after sign-in to offer the current account's exact saved task.
Only `ready` includes coordinates. `empty`, `unavailable` and `read_only` return an explicit
`target: null`; an unavailable target stays unavailable rather than opening another row.
Do not use a saved pointer to override an explicitly requested deep link.

An administrator may deliberately save or clear the pointer with
`POST /api/workspace/continuation` and the workspace request marker. Carry the GET version and a
new operation UUID, send `target: null` explicitly to clear, and re-read GET after acknowledgement
or a version conflict. A retry acknowledgement can be older than the current pointer. There is no
account selector, external URL, content copy, review decision or reliance change. See the
[continuation integration handoff](../work-continuation.md) for lifecycle, exact selectors and errors.
The real HTTP harness runs the live response-schema checks inside the existing isolated PostgreSQL,
API and Workbook Worker setup: `python -B tests/integration/test_work_continuation.py -v`
(Docker Compose and PowerShell 7.6).

## Upload → poll → read

| Request | What the UI should do |
|---|---|
| `POST /api/documents` | Send exactly one `file` part and an `Idempotency-Key` UUID. Store the returned `id` and relative `Location` after `202`. Upload the workbook and certificate separately. Acceptance means the original and queued job are durable, not that reading has finished. |
| `GET /api/documents/{id}` | Poll while `state` is `Queued` or `Processing`. A retry can move back to `Queued`; skipped states between polls are normal. Start at 2 s, back off on connection problems or `503`, cap at 10 s and pause when the view is closed. Resume from the saved ID, not by uploading again. Stop on `Completed` or `Failed`. |
| `GET /api/documents/{id}/result` | After `Completed`, render the persisted fragments and located warnings. After `Failed`, display a safe message based on `failureCode`, not an empty result. GETs have no processing side effects. |
| `GET /api/documents/{id}/candidates` | After `Completed`, inspect optional field assertions against their literal page or native cell evidence. This does not replace the technical result or approve a fact. |

On a completed receipt in **Documents**, **View original JSON** expands the full body of the authorized result request as plain text, without requesting it again, localizing it or reserializing it. This is the persisted technical reading, not the uploaded file, the raw reader-provider response or human review. The JSON is kept only in the current receipt view; it is not saved in browser storage.

**Browser upload example** (the caller creates and retains the key before its first attempt):

```ts
async function upload(file: File, operationKey: string) {
  const data = new FormData();
  data.append("file", file);
  return fetch("/api/documents", {
    method: "POST",
    headers: { "Idempotency-Key": operationKey, "X-Workspace-Request": "1" },
    body: data,
  });
}
```

Use `crypto.randomUUID()` per intentional file submission. Let the browser set the multipart boundary. If the response is lost, retry the **same bytes, mode and key**; the same receipt is returned even if processing already finished or the file was renamed. For a changed file or mode or a deliberate new submission, use a new key. Handle `400` (input), `413` (file too large) and `415` (unsupported format or MIME mismatch) without retrying the unchanged request.

### Intake policy for a new operation

The filename and extension are untrusted and do not affect routing. The API checks the bytes against the declared MIME type; `application/octet-stream` allows detection where the content is distinguishable. Single-column CSV and TXT require their explicit media type. An admitted file can be irrelevant to the product case: `202` means stored and queued, not readable, relevant, or safe to distribute.

| Input | Local upload (no provider) | Explicit OCR (`X-OCR-Provider: spur`) |
|---|---|---|
| PDF | Checks version signature and final cross-reference footer. Stores the original without opening the page tree or checking encryption. | Same admission; Worker rejects encryption or conversion failure as `document_not_renderable` and more than 20 printed pages as `too_many_pages`. |
| XLSX | Checks bounded ZIP metadata, manifest and workbook root. The native Worker reads stored cell values; it never calculates formulas or follows links. See the [native workbook policy](#native-workbook-evidence) below. | Same admission plus rejection of a recognized macro-project part. Worker checks the whole package before LibreOffice. Formulas (including cached values), external links, unknown relationships and unsupported embedded/active content fail as `document_not_renderable`. |
| DOCX / PPTX | `415`. | Same Office admission and preflight as XLSX, with the respective main part and MIME. Rendered results have page, not cell/sheet, locators. |
| UTF-8 CSV / TXT | Valid CSV is stored; TXT is `415`. | Valid CSV and explicitly declared printable TXT are rendered as literal text, not as formulas. |
| PNG / JPEG | `415`. | Signature and 4 MiB image-byte cap at admission; the Worker requires a decodable single frame of at most 20 million pixels before forwarding even an image that fits the wire budget. |
| Empty, incomplete multipart, missing/extra file part | `400`. | `400`. |
| Unsupported/encrypted Office container, detectable incomplete PDF/ZIP envelope, wrong MIME | `415`. | `415`. Damage not detectable from the envelope can instead produce an asynchronous failure. |
| Upload too large / Office archive limits | Configured upload byte limit (default 20 MiB), otherwise `413`. OOXML metadata over 4,096 entries or 128 MiB reported expansion yields `415`. | Same, with an additional 20 MiB document ceiling. Worker checks actual ZIP entry lengths/checksums and a 32 MiB per-part ceiling; unrenderable packages fail before the private reader. |

Local uploads do not route to SPUR; the offline fixture lane still selects only its exact synthetic input. Explicit OCR validates the original and prepares **all** page payloads locally before the first private reader request. A failed preflight has no OCR result or provider call. This is format/processing admission, not malware scanning, full PDF/OOXML schema validation or a security guarantee for opening the original elsewhere.

**Do not treat errors as empty evidence.** Errors use `application/problem+json`; branch on the stable `code`, not the English `title`. Upload `409/idempotency_conflict` means the key belongs to different bytes. On result retrieval, `409/result_not_ready` means return to status polling; `409/processing_failed` is terminal. `404/document_not_found` means the ID is unknown, not queued. Never display or log raw internal failures.

### Native workbook evidence

Local XLSX uses the existing receipt, result and version `1` envelope, with `readerVersion: "workbook/1"`. Each nonempty value has `method: "native"`, `locator: {kind: "cells", sheet, range}` with exactly one explicit A1 cell, and `cell.kind` and `cell.source`. Sheet and cell order are the order recorded in the original workbook XML. `workbook.sheets` lists worksheet names/visibility in tab order; hidden and very hidden worksheet parts are not parsed, and a sheet-level warning marks each skip without claiming a cell. Hidden rows or columns inside a visible sheet can still contribute values: this is not a sheet view, privacy filter or anonymization. Chart sheets and other non-worksheet tabs are outside this reader's supported subset.

- `text` preserves stored XML character data (including ordinary whitespace and rich-text run content), not Excel's display formatting or a normalized business value. For example, `12.30` stays `12.30`; the separate cell `CAD` is its own evidence. A number formatted as a date in Excel remains a numeric serial. The reader does not interpret style-derived currency, dates/epochs, merged ranges, or escaped Excel display characters; an explicit OOXML date is returned as its original lexical value. This is not a rendered workbook, header association or unit inference.
- `cell.source` is `literal` or `formulaCache`. Formula expressions are neither executed nor returned. A stored cache can be stale, a numeric zero is still a value, and an explicitly stored worksheet error is retained as `kind: "error"`, not a usable number.
- `nonValueCells` records only explicit addresses without nonempty text: `blank`, `formulaUnavailable`, or `formulaCachedEmptyText` (a present empty string cache). Coordinates absent from this list and the fragments were not enumerated. No placeholder, implied zero, or guessed range is emitted.
- This path never starts an Office converter, follows a package link, calls OCR or schedules an index. It reads only recognized XML parts from the archive itself; unknown parts, hyperlinks and external connections do not supply values. External worksheet/string-table relationships, DTDs and recognized active package parts (macros, ActiveX, embedded objects or macro sheets) fail closed. This does not attest to safety for opening the original in an Office app.
- After the API's 4,096-entry and 128 MiB declared expansion limits, the worker caps the original at 20 MiB, metadata parts at 256 KiB, each worksheet/string-table XML part at 8 MiB and all decoded parts at 32 MiB. It checks actual lengths and CRCs for selected parts. The limits are 64 worksheets, 5,000 explicitly stored visible cells, 20,000 shared strings, and 32,767 UTF-16 code units per cell, 524,288 across result values and 2,097,152 across shared strings. No partial result is published on a limit, corruption or timeout; inspect the receipt's safe `workbook_over_budget`, `workbook_unreadable` or `document_timeout` code.

An XLSX sent explicitly to OCR does not use this lane. If printable, it returns only `ocr` fragments and printed `page` locators; a formula-bearing workbook may fail the OCR preflight even when its stored values can be read locally. No automatic fallback or change to historical terminal receipts occurs. The optional candidate projection retains the resulting locator type.

### Field candidates (read-only)

Both workspace roles may use this separate GET. The response has a receipt-level `documentId`, a numeric projection `version: 1`, and `assertions`. Each assertion has a stable `field`, a verbatim `rawValue`, nullable `normalizedValue` and `unit`, a `status`, and one or more literal `evidence` excerpts with their locators. Amounts remain strings (no floating-point conversion, currency conversion, implicit zero or implied unit). A normalized country is a supported, single canonical code **for the source's assertion**, not independent proof. `declaredOrigin` includes a generic “Origin” or “Country of origin”; `manufacturingOrigin` requires an explicit manufacture label. Supplier names and addresses never provide either field. `unitCost`, `extendedCost` and explicitly `declaredValue` remain different bases.

- Printed OCR retains its original English and French labelled assignments, then appends candidates for unambiguous delimited table rows and explicit document metadata. Offline OCR may include optional word rectangles in `fragments[].words`. Review proposals with `rowContext.geometry: true` refer to visual lines in the indicated fragment; they cite the original heading, cell and distinguishing identifier when different. Unsupported layouts do not supply inferred cells. It retains the original one-based page and exact excerpt, never an invented region or worksheet cell. A page, line, or empty reading-warning list does not prove one record. Table candidates cite both their row and header. A row identity never carries to another data row, page or receipt. Reopen `/result` for the complete reading and its warnings.
- Native XLSX requires a recognized part heading and another supported heading in a contiguous column block, and a non-placeholder part in its data row. Blank columns isolate header blocks; blank rows, new headers and totals stop the current interpretation. Value, header, and any explicitly associated unit/currency cells keep separate exact A1 citations and each one's `cellSource`. A `formulaCache` is a stored, possibly stale result, not a calculation or an approved literal. Textually ambiguous separators such as `1,234` or `1.234` do not provide a normalized amount; a typed native decimal with a point can.
- `candidate` means a supported form was found, never approval. `unresolved` retains the located raw assertion when a value, unit, country or association cannot be supported. `conflict` retains competing normalized alternatives in a single native block row or textual line without choosing one. Competing identifiers in that scope prevent attribution of other candidates; independent lines, rows, pages and receipts stay separate for a human to compare.
- `200` with no assertions means no rule produced a candidate, not verified absence. `409` matches the result route's pending/failed distinction. `422/candidate_projection_over_budget` returns no partial data (5,000 assertions, 1.2 million value/excerpt UTF-16 code units, 64 recognized headings or two auxiliary headings of a given unit kind per block); the original result remains available. `503` does not mean there was no evidence. Render all excerpts as untrusted plain text.

The projection reads stored JSON only. It never changes the technical result, starts OCR or embeddings, reopens originals, fetches a website, verifies a source's relevance or persists human review. A page receipt is not a dated website claim; a separately reviewed website assertion needs its captured URL and date as described in the [offline evidence reference](../evidence-reference.md).

## Durable review by receipt

In HTTP mode `GET /api/documents?offset=0&limit=25` lists receipts for the authenticated
workspace (newest first). For a stable forward traversal during new uploads, pass the server's
`nextCursor` as `cursor` on the next call, without `offset`; stop at null. Numeric offset
pagination remains available for compatibility. It returns only id, reading state,
media type, creation time and whether OCR was requested. Bookmarks are optional.
Product-level links and decisions use separate [private product endpoints](openapi.json);
see the [walkthrough and evidence rules](../product-proof.md).

In HTTP mode, follow **Review this receipt** from Documents or enter its ID in **Review queue**. The private hash routes `#/review/{id}` and `#/review/{id}/assertion/{assertionId}` reopen a known receipt or a saved historical assertion after sign-in, even with no browser bookmarks. **Products** and **Problems** have separate receipt sections at `#/products/{id}` and `#/problems/{id}`. Browser bookmarks keep only recent confirmed IDs per workspace account for convenience; they are not a receipt inventory. The explicitly synthetic queue (`#/review/demo` in HTTP mode) has local fixture IDs, decisions and settings; none is imported as a server decision.

| Request | What the caller should do |
|---|---|
| `GET /api/documents/{id}/reviews?offset=0&limit=25` | Get the current projection's `items`. Keep the opaque, receipt-scoped `assertionId`, render `source` verbatim and show the latest event (or unreviewed if `version: 0`). Follow `nextOffset` until null. Never derive IDs from a value, a field name or an old browser-local ID. |
| `GET /api/documents/{id}/reviews/{assertionId}?afterVersion=0&limit=25` | Read the original source, head `version`, `latestDecision` and ascending `history`. Follow `nextAfterVersion` until null. The head is current even when requesting only old history or a cursor beyond the head. A saved historical source can still be opened by its original ID after a projection revision that removes it from the current list. |
| `POST /api/documents/{id}/reviews/{assertionId}/decisions` | Administrator only. Send the workspace cookie, `X-Workspace-Request: 1`, JSON with a new `operationId` (a nonzero UUID), the displayed `expectedVersion` and an explicit `action`. The server alone supplies `actorId`, `decidedAt` and the cited source. Read the new head after success; the response itself is the appended (or replayed) event. |

- `accept` accepts the normalized assertion for this source; it does not approve the document or product. `correct` requires a nonblank reason and a valid value for the original field type. Send measured values as invariant numeric strings with a decimal point, no grouping separators, and a separate supported `correctedUnit`. Only non-measured fields omit the unit. Corrections are manual judgments; preserve and show the original value and citations beside them.
- `reject` and `unresolved` record a decision but do not establish a value. Do not send corrected fields for them or for `accept`. An absent assertion has no ID to mutate. A located unresolved or conflicting assertion supports only `reject` or `unresolved`; send neither as an approved value. Independent assertions, including conflicting ones in different receipts, are never consolidated here.
- All list and history requests default to 25 items and cap at 50. List offsets are ordinal in the current projection (0–5,000). The API inherits the candidate projection's source limits. Decision JSON is capped at 8,192 bytes; reason, value and unit are limited to 500, 512 and 32 UTF-16 code units respectively. Do not send client actor/citation or any other undeclared field. Treat evidence and reasons as untrusted plain text and avoid preserving them in browser storage or logs.
- After a network failure or `503`, retry unchanged with the same operation ID and same authenticated actor. The original event can be returned even after a newer one exists; reload before applying anything to a tracker. `409/review_operation_conflict` means the ID was already bound to a different request (including actor); `409/review_version_conflict` requires reloading and an intentional new operation, not a blind version bump. `409/review_source_unresolved` is not retryable as an accept/correction. Respect 401 and 403; use reading-state problems for polling uploaded files and never treat a failed save as approval.

The workspace keeps an uncertain decision request in memory while its form remains open. If it has closed or the account changed, reopen the assertion and check its current decision and history before deciding again. The UI confirms a write against a new GET; it does not apply a successful POST body optimistically. The source pane keeps verbatim text, original locator and formula-cache provenance separate from the reviewed value.

The receipt view reads all pages of current review heads. Its native lines group only same-receipt, same-sheet, same-row citations with headings verified in a contiguous text block in the persisted reading. When that relationship cannot be established, it shows independent assertions (including OCR assertions even if they share a page). The unit/extended/declared cost counts describe projected assertions and reviewed values by distinct currency; no sums, exchange rates, legal origin, tariff determination, or attachment to the synthetic BOM are implied in the receipt view. The private Problems section shows located gaps and conflicts without substituting values. Reading links target the persisted page or exact native cell; no original-file download or private buyer publication is added.

See the [OpenAPI examples](openapi.json) for each action, response and machine-readable problem. See [review migration and rollback](../ARCHITECTURE.md#candidate-review-migration-and-rollback) before deploying.

## Guarded exact proof cases

Read `GET /api/documents/{id}/proof-case` with the current `projectionVersion` and exact
`rowKey` from Observations. To inspect a second operand, pass `sourceDocumentId`,
`sourceProjectionVersion` **and** `sourceRowKey`. Send all three or none. A missing, repeated
or unknown selector fails; a stale generation never substitutes a different row. Both signed-in
roles may inspect original located claims, review heads, the baseline, availability blockers,
any current comparison and up to five recent attributed case actions. A missing review is
version zero, not a reviewed value. A recorded link is not necessarily usable evidence.

Only administrators may POST an explicit intent to the same URL with
`X-Workspace-Request: 1`. This also requires the deployment flag and the recorded operator
database switch. `writesEnabled` and `availableActions` are case signals, not role grants.
Send the current `caseId`, `expectedDigest`, a fresh `operationId` and a plain-text reason.
Use the server's exact assertion references; do not submit an actor, a locator copy, an excerpt,
an arbitrary URL, or a source hash. The server validates the action and both exact operands
against current review versions and documentary qualifications.

| Intent | Additional inputs |
|---|---|
| `establish` | Approved identity assertion versions on the target row. For exact legacy adoption, also supply the presented `legacyLineId`; omit it for a new baseline. |
| `link` | Full source selector and current assertion versions for identity, origin and necessary documentary qualification. Not a review or reliance decision. |
| `renew` | Same full source selector, fresh pins and `linkId` set to GET's exact `renewableLinkId`. Appends one replacement; the previous chain remains historical. |
| `rely` | `field`, the comparison's opaque `revision`, `expectedVersion` (zero before the first decision) and `decision`. Only `rely_on_source` takes both the eligible `linkId` and its `assertionId`. `keep_baseline` requires eligible reviewed baseline evidence. `unresolved` selects no source. |

Use the receipt's Review API for review itself. A reapproved value at a new version cannot
silently renew a link. Copy the comparison `revision`, not the printed BOM revision.
The POST returns the action acknowledgement, not the current case; re-read GET. Retry an
uncertain result with the same actor, URL operands and payload while writes remain enabled.
Another intent with the same operation ID conflicts. After a stale case or comparison, reopen
it and reconsider instead of incrementing the version blindly.

See [guarded proof and rollback](../product-proof.md#guarded-version-pinned-proof-cases) and the
[canonical OpenAPI wire](openapi.json). The populated synthetic V2 → exact V1 → V2 integration
harness checks live response shapes inside its existing isolated test environment.

## Private value tracker

An authenticated administrator or reader explicitly selects a native BOM receipt from the
private inventory. `GET /api/product-lines/tracker/scopes?bomReceiptId=…` returns cited
product/revision choices, or an empty list when a scope cannot be established. Then send
`GET /api/product-lines/tracker?productKey=…&revision=…&bomReceiptId=…`; optionally add
`costingReceiptId=…` for a separately selected costing source. These reads do not save the
selection, open original files, or enqueue any processing. A missing receipt is a 404;
a pending or failed receipt is a 409. A published receipt that does not prove the
requested scope yields an empty or incomplete view with explicit issue codes; it does not
fall back to another product, revision or receipt.

The view includes `asOf`, the UTC calendar date actually used to qualify evidence.
`costBasisDate`, when present, identifies a uniquely printed ISO date and its exact
native cell in the selected BOM. It must be grouped in the same native note area
as the unique statement of the material cost basis; visual spacing is acceptable.
Several annotations, malformed text or an unbound date yield null. Neither the
optional costing receipt, receipt date nor evaluation date substitutes for it.
A missing or zero cost on another input does not erase a clearly cited printed date.

Each row retains its native cell citation. An optional `observation` supplies the
receipt, current projection version, stored opaque row key and source fingerprint
verified together in one read-only batch in the same snapshot. The reader compares
the same physical workbook sheet, row, header and column block; sharing a part or
row number does not select another band. If unavailable or ambiguous, `observation`
is null and `observationIssue` is `observation_unavailable` or
`observation_ambiguous`; a verified address has a null issue. Neither state alters
inputs, original citations, prices, or proof. To open it without accidentally
reading a changed publication, include its `rowKey`, `projectionVersion` and
`sourceFingerprint` on the [exact observation read](#inspect-the-private-business-result).

Each line distinguishes native workbook values from qualifying, current, linked Product
proof. Origin follows the workbook baseline for the exact selected receipt and physical
input row. Manual references, another revision or receipt, supplier addresses, HS codes,
undated or otherwise unqualified origin statements, and withdrawn review decisions do not
support origin. In-force independent origin sources may disagree; a current applicable
Product reliance decision can resolve a conflict, not a superseded decision. The
product-proof ledger remains keyed by product and line; a second receipt with the same
line does not inherit the original receipt's evidence. A per-line `suggestedHs` is a
native workbook quote with its cell and heading, not a reviewed classification or
an origin operand.

The material basis is the sum of like-for-like, cited extended material costs per finished
unit, without currency conversion. `knownValue` and its regional (Canada, Mexico or
United States), non-regional and unknown-origin buckets may be a subtotal if costs are
missing. Multiple currencies yield no combined amounts. `totalValue` is non-null only
when the scoped material denominator is complete; `evidenceCoveragePercent` is
`100 × (regionalValue + nonRegionalValue) / totalValue` for a positive complete
denominator. `regionalEvidencePercent` uses only `regionalValue` as the numerator.
Both are null with an incomplete or zero denominator and labeled separately.
`priorityIndex` is the zero-based physical index into the returned `lines` for the
largest strictly positive comparable cost with unknown documentary origin. Ties
retain source order. It is null for incomplete or zero denominators, incomparable
amounts, or no positive unknown value. A missing cost and genuine zero are distinct.
Separately reported standard finished-unit cost, even if its revision
matches, is not the material denominator or a net-cost determination. These are private
documentary evidence metrics, **not** a regional-value-content percentage, origin
certification or eligibility decision.

## Index → search (optional SPUR overlay)

| Request | What the UI should do |
|---|---|
| `GET /api/documents/{id}/index-status` | Poll `AwaitingReading`, `Queued` or `Processing` separately from OCR. A completed OCR result is readable immediately. `Skipped` means no readable text; `NotApplicable` is not eligible; `NotIndexed` means the earlier result has no index job. `Completed` and `Failed` are terminal for indexing. |
| `GET /api/search/stats` | Read whether embeddings are configured and how many excerpts and documents match the active profile. This never sends text to SPUR. |
| `POST /api/search` | Explicitly submit JSON `{ "query": "demo certificate", "topK": 8, "documentId": "<receipt UUID>" }`. Query length is 1–1000 after trimming; `topK` is optional (1–50) and the receipt scope may be omitted. When compatible results are available, it sends only the query text to SPUR. No document is created or reindexed by this request. |

There is no public `POST /api/documents/{id}/index` operation and no client callback. The OCR worker schedules indexing atomically when publishing; public status and reading contracts are unchanged. For PR #7 search clients, `locator` stays a display string and `sourceName` stays nullable (always null for new indexes); use the new structured `pageLocator` to open the matching page on the receipt. Keep locator strings and excerpt content as plain text. Provider rejection or downtime is a problem response, not an empty result. See the [semantic search runbook](../semantic-search.md) for model and privacy settings.

## Build against the synthetic examples

Import the OpenAPI file into your local mock tool, or read the named example bodies directly in UI tests. No new runtime dependency is required. From the repository root, this command prints the exact payload for the cropped PDF:

```sh
node -p "JSON.stringify(require('./docs/api/openapi.json').paths['/api/documents/{id}/result'].get.responses['200'].content['application/json'].examples.unreadableSection.value,null,2)"
```

For an HTTP mock, if [Prism](https://github.com/stoplightio/prism/blob/master/docs/guides/01-mocking.md) is already available, run `prism mock docs/api/openapi.json` locally. On a status or result GET, choose a named example using the mock-only header `Prefer: code=200, example=unreadableSection` (use `example=processing` for status). Static examples do not advance time, honor upload keys, or substitute the request ID into responses. Select each case explicitly; use example IDs when testing correlations. Do not send this header to the real API or upload real documents to mocks.

| Workbook example + certificate example | Expected comparison (human review, not a backend verdict) |
|---|---|
| `materialsRow` + `unconfirmedLink` | Only the supplier matches. Show “Link unconfirmed”; do not attribute the PDF to the part. |
| `materialsRow` + `originNotDemonstrated` | Part and certificate IDs match. In this complete, legible sample the PDF gives a grade and supplier address, not a declaration of origin. Do not use the address as origin. |
| `materialsRow` + `unreadableSection` | The IDs still match. Show the page-1 reading warning and invite inspection of the original. Do not claim the origin statement is absent. |

`Materiales` is the synthetic worksheet's literal name, not UI copy. Display original page numbers or worksheet names and A1 ranges; CSV rows and columns are one-based. Render text as untrusted plain text. A technical `Completed` may have warnings and no usable fragments. Never infer an evidence verdict from an empty warnings list. Original-file preview/download and an internal Worker/reader contract are not exposed by the public API; locators are not public file URLs.

### Native CSV coordinates and limits

The `native-csv/1` reader uses one-based logical record and physical column
coordinates (`csvCell`). Quoted commas, doubled quotes and embedded line breaks
remain part of the literal field; native reading never evaluates a formula.
CSV does not declare display or numeric types. A file with a single column must
be declared `text/csv`. The `csv` extension describes the logical `rowCount` and
explicit `blankCells`; blank locations never carry a fabricated text or numeric
value. The `nativeCsvCells` example shows a gap between two populated columns.

The same strict UTF-8 grammar is used for admission and verification. The
local tabular worker reads up to 5,000 explicit cells, including blanks, 32,767
UTF-16 units in one value, and 524,288 units in all values. Inputs over the
processing budget fail with `csv_over_budget`; a bad CSV fails with
`csv_unreadable`. A syntactically valid all-blank CSV publishes a located
`csv_no_values` warning with no fragments. No local outcome starts OCR or a
semantic-index request.

## Verification and delivery boundary

Run `pwsh -NoProfile -File tests/contract/Test-DocumentContract.ps1` from the repository root (PowerShell 7.6). It checks the named response examples against their schemas offline, including negative cases. Run `python -B tests/integration/test_document_api.py` to exercise real HTTP and PostgreSQL: durable acceptance, concurrent replay, persisted state/result reads and terminal errors. Worker transitions and result payloads are seeded privately in the test database; these API-only tests do not certify the Worker. The separate Worker and browser suites run the private fixture reader and verify publication without seeding the successful result.

The [backend error dictionary](../backend-resources.md) defines safe problem and job codes. `failureCode` may carry a vetted private reader cause; never display raw provider diagnostics.

### Inspect or rebuild an index

Authenticated readers and administrators can call `GET /api/documents/{id}/chunks` to inspect the published excerpts in source order. No originals, vectors or provider calls are involved. An administrator can use the inspector's **Re-index** action (`POST /api/documents/{id}/reindex`, workspace marker required) to queue fresh embeddings from an existing completed OCR transcript. Poll index status after HTTP 202. A local-only receipt or skipped index cannot be upgraded to OCR through this route. There is no synchronous upload-and-index or automatic re-reading of an original.

## Workspace controls restored after PR #24

- Document reads, original OCR JSON, review decisions and the synthetic public passport remain separate. Document upload still requires choosing a lane deliberately: a failed OCR submission is not an implicit local upload. A receipt links back to its exact page or native cell. The optional `GET /api/documents/{id}/original` is a private attachment, not a public preview. It checks the admitted byte count and SHA-256 and does not release originals in protected object mode.
- The legacy administrative bucket routes (`/api/storage/health`, `/objects`, `/objects/{name}`, and `/objects/{name}/signed-url` under that prefix) are unavailable to readers. Disabled inventory is empty; signing, download and removal require a separately configured bucket. No staging-original credentials are reused for this panel.
- `POST /api/audit/suggest` is administrator-only and off by default. Enable `Spur__AuditEnabled` only with explicit permission to send an explicit claim and matching indexed excerpts from receipts authorized for external OCR to the configured SPUR chat service. Audit is workspace-wide across that eligible corpus; locally processed receipts stay outside it. The GLM primary (`spur-glm-5-3`) falls back to Gemma (`spur-gemma4`) once on provider failure; see [the audit agent guide](../audit-agent.md). No indexed hits means no chat call; findings must cite a retrieved chunk, remain advisory and never change or publish a product.
- `POST /api/hs-codes/suggest` is administrator-only and protected by the workspace header. It is **off by default**, including when OCR is configured. Enable `Spur__HsSuggestionsEnabled` only with explicit permission to send indexed excerpts and product context to the configured SPUR chat service. Supply a chat key/model and an authorized embedding profile independently. No indexed hits means no chat call; returned candidates must cite a retrieved chunk, remain advisory and never change or publish a product. Only receipt review decisions use durable T6 storage. Local and CI tests use synthetic stand-ins, not vendor credentials.

### Reviewed certificate period

A structured SPUR reading of a single-page exporter/producer blanket form can append cited type, issuer and validity candidates to its single covered goods row. The printed issuer and both period endpoints must agree across sections. Existing review targets are unchanged; approval alone does not change material coverage. An explicit reviewed blanket-supplier link is required for this association.

A private Product link can return `validFrom`, `validTo` and a `certificate` assessment.
When present, `certificate.reviewedProofs` contains reviewed metadata values, assertion IDs,
versions and the original cited assertions. Reopen the assertion in the receipt's Review view
to see its decision and actor. Eligibility is checked server-side at write time as well as on
read. A reliance decision snapshots its competing sources; the historical certificate proof
is not evidence that the certificate is still current. For `rely_on_source`, the saved
`assertionId` identifies the chosen assertion among that event's `comparedSources`.
A manual baseline is comparable but not evidence: its `baselineEligibleForReliance` is false,
and posting `keep_baseline` returns HTTP 409 (`product_reliance_unavailable`) without writing
a decision. See [Product proof](../product-proof.md).

### Inspect the private business result

For an exact tracker or other saved row address, pass `sourceFingerprint` only
with both `rowKey` and an explicit `projectionVersion`. It is 64 lowercase
hexadecimal characters. With the optional pin, a changed observation run or
technical publication returns `409 observation_version_changed`, without rows.
Unpinned reads retain their existing receipt, pagination and pending behavior.

An OCR source row whose sole text matches the lexical form of a complete
known label can carry `unavailableValue: { label }`. This means only that no
verified associated value is available on **this physical row or line**.
The text could instead be a title or homonym; the response does not assign
a field, claim that a value was printed elsewhere, borrow from adjacent
lines, or diagnose a cause. The label is the existing literal at the
existing row locator. Classified headings and rows, unrecognized text and
context-only abbreviations do not carry this property. A list item and its
exact row read offer the same disclosure without changing stored fields,
issues, coordinates, counts, review or proof authority.


The private web workspace opens a receipt at its business details first. Follow a named row to its literal fields, source coordinates and separately labeled recorded links or possible matches; no review is required. From an exact citation return to its pinned row or the originating directory. A native sheet cell, a CSV coordinate (including an explicit blank), and a PDF transcript line or visual band are not interchangeable. The technical reading and policy-permitted original remain separate from this provisional view.

`GET /api/documents/{id}/observations` returns the technical reading state and the provisional publication status separately. A worker may still be preparing rows after the reader finishes. A partial publication can have usable fields; a missing normalization is not a zero. No review, processing request, or proof link is created by this GET.

Rows carry the exact physical locator, original literal, normalization (if defensible), unit, source status, citation excerpts and issue codes. The read model reports the published row/field totals independently of the current page. Use `limit` and the returned `nextCursor` to inspect rows in physical order. To reopen one exact row use its URL-encoded `rowKey` instead of a cursor; unknown rows return 404, not all rows. A cursor from another receipt or projection version is invalid. `originalDownloadAllowed` reports policy, not file availability: when false, do not offer an original download. Use the existing authenticated reading/result route for technical details.

When storing or sharing an internal navigation target, include its returned `projectionVersion` along with the document and row. A version mismatch returns 409. Reopen the current document rather than silently selecting a replacement row.

Use [the private evidence directory](../evidence-directory.md) to find the receipt or physical row across Documents, Results, Products, Materials, Suppliers, Certificates and Exceptions.

For native documentary workbook rows, a uniquely placed `Valid From` cell is now appended to the existing candidate review list **after** the original candidates and their review IDs. The printed start can veto premature evidence on that exact row even if nobody selects its review. It is never copied into the approved link `validFrom` without review. Bounds are inclusive calendar dates in UTC; another row's or sheet's dates are not substitutes. Contradictory or unreadable nonempty start values withhold coverage. The old eligibility of an absent or in-window and never-reviewed start is preserved. Once the start has an explicit review, a rejected, unresolved or superseded choice cannot silently qualify a saved use; a current approved version cannot be borrowed by an older link that did not pin it.

A reference recorded before the observed start remains ineligible after the calendar reaches that date (`source_not_current`). After the row is itself eligible, a scoped case may offer an explicit renewal for that exact saved link using current selections; adopting the baseline alone does not renew it. The original association and any superseded reviews or reliance remain available as history.

### Check use and applicability in either direction

From one private observation row call `GET /api/documents/{id}/applicability?rowKey=...` and include its `projectionVersion` in saved links. The answer uses one UTC date and a consistent read snapshot. No request to this endpoint creates or updates a relationship. The selected row, its label, source fingerprint, locator and optional exact tracker scope are returned even when applicability cannot be assessed.

- `recordedUses` is what an administrator **actually linked**. Use the state, current restrictions, stored identity and assertion versions to tell a usable link from restricted or historical reliance. A missing current target does not erase the original decision. Optional `declaredOriginCheck` supplies both original value citations, in the request direction, when the recorded physical rows have independently comparable, conflicting declared countries. This describes the original discrepancy even if documentary use was subsequently authorized or has become historical.
- `suggestions` are not proof. Compare the cited identifiers on **both** sides of each check. Results with incompatible lot, supplier, revision, validity or unknown scope must not be presented as eligible. A shared name alone is not an identity key. Two distinct physical rows may belong to the same document.
- Once the two scopes and identity bases can be compared, an independently cited, unique reported `declaredOrigin` on each side also yields a check. The source and target citations follow the direction of the read and identify the actual values, not their headers. Different declared origins add `applicability_origin_conflict` and keep the suggestion restricted; agreement does not verify either origin. Missing, unrecognized, ambiguous, or unlocated values and manufacturing-only claims do not supply this check. This is not a search key, link, reliance or coverage decision; existing validity and other restrictions still apply.
- `lookupState` distinguishes a performed search from insufficient identifiers or an unsupported row. The two windows return up to 20 unrecorded candidates and 20 recorded uses independently. Matching current row identities and saved physical counterparts are checked before either cap; a recorded use outside the returned prefix does not become a suggestion. `lookupState: limited` means another distinct unrecorded candidate exists, while `truncated` also covers omitted recorded uses. Do not convert a limited search into “no other matches”. Use a returned tracker scope only when it names the exact BOM receipt, product and revision.

When an otherwise qualified independent declaration disagrees with the selected BOM's exact declared origin, neither a saved association nor a source review adds documentary coverage. A linked reference stays recorded. `origin_bom_review_required` means the original BOM claim still needs a review that establishes a current comparable value; rejecting it or leaving it unresolved does not supply one. With comparable reviewed values, `origin_conflict` lasts until an authorized operator separately chooses an eligible independent claim on the current comparison. The BOM is not independent proof. The conflicting comparison revision pins both technical publications and the cited review versions; previous reliance is still historical but cannot transfer to a new reading, or to a different source, scope or review version. No earlier event or unrelated comparison digest is rewritten. An absent comparable BOM country does not prevent an otherwise valid explicit link from contributing.

A fresh conflicting pair can be inspected in the exact proof case, including the current reviewable assertions on both sides. The case blocker `applicability_origin_conflict` explains why it cannot link or renew against those original observations. Reviewing or correcting an assertion does not rewrite the original; to qualify a new independent source, use a filed source whose attributable declarations agree with the selected scope. A still-current recorded link does not become a new association when a separately eligible reliance is saved.

On a coverage line, open the original input only with its returned `observation` pointer: `GET /api/documents/{documentId}/observations?rowKey=...&projectionVersion=...&sourceFingerprint=...` (URL-encode the row key). Keep the exact material citation when no pointer is available.

The additive applicability migration indexes normalized part identities and reverse lookup of previously recorded links. It does not change decisions or backfill proof. Rehearse lock and statement budgets on a populated, isolated restore of the staging schema before any shared promotion.
