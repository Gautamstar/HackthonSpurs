# Private evidence directory

`GET /api/workspace/evidence/{collection}` lists versioned provisional observations in the
authenticated installation. Reader and administrator accounts see the same workspace data. This is
not an account-sharing, public passport, proof, review, upload or indexing endpoint.

| Collection | One item represents |
| --- | --- |
| `documents` | One admitted receipt, including those still waiting for reading or projection. |
| `results` | One physical projected row other than a header, including partial or unclassified text positions. |
| `products` | One exact receipt, projection generation, observed physical BOM scope, printed product and revision. |
| `materials` | One observed material row, scoped when the source supports it. |
| `suppliers` | One located supplier name occurrence, or a printed supplier identifier when no name is present. Same-name mentions are not merged. |
| `certificates` | One physical scope with an explicitly supported certificate/declaration type, never bare origin text. This is not a validity verdict or an eligible link. |
| `exceptions` | A safe known processing/projection failure, unclassified document, or a located row with a known issue needing attention. Ordinary unreviewed fields are not a queue. |

## Request and page consistency

- Use `q` for a literal case-insensitive substring of the label, media type or relevant typed
  fields. It is not a wildcard, semantic search or analysis of an original. The maximum search
  input is 128 characters; no providers or embeddings are used.
- Filter with optional exact `status` and/or `kind`, or `documentId` and an exact `scopeKey`
  from that receipt. A scope without its owning receipt is invalid. A nonexistent scope is empty.
- Sort with `newest` (default), `oldest`, `name` or `name-desc`. Name sorts put unnamed rows
  last and order normalized case-insensitive keys using a deterministic collation. Physical
  identities break ties. The server filters the entire selected collection before paging.
- Use `limit` from 1 to 50 (default 25). Follow `nextCursor` until null and keep the same
  collection, status, kind, search, sort and scope. The cursor references an anchor and binds to
  the query and projection generation without including a document label or excerpt. It does
  not authorize access. Invalid, stale and differently bound cursors return a safe 400.
- A fixed dataset traverses without duplicate or skipped rows. Paging is not a cross-request
  frozen snapshot while uploads or publications are changing. Global substring searches may
  scan the selected typed fields; existing generation, receipt, kind and scope indexes bound the
  relevant lookups. Request size, SQL time, page size and returned fields are bounded.

## Response

The response has `items` and nullable `nextCursor`. Each item carries opaque `id`,
`documentId`, `mediaType`, `createdAt`, separate original `readingState`, projection
`status`, `kind`, nullable `label`, `projectionVersion`, `rowKey`, `scopeKey` and
`locator`, plus known `issues`, `fields` and nullable `scopeCount`.

A terminal run uses its reported outcome (`available`, `partial`, `unclassified`,
`unavailable`); a live run is `queued` or `processing`. Without a run, a failed reading is
`unavailable`, a completed reading is `awaiting_projection`, and an earlier reading is
`awaiting_reading`. Missing, ambiguous and failed readings are not a successful empty result.

Document labels summarize one actual observed printed title or type, not an original filename.
A mixed inferred type or absent label is honest absence; show the known type/status rather than
guessing a title. `scopeCount` on document-level entries counts distinct observed BOM revisions
and explicit declaration scopes. It does not claim evidence coverage. For a row it is null.
Inspect the scope directory rather than treating a representative document label as the entire
contents of a multi-scope source.

This is a summary. Labels are limited to 256 characters and row items include up to 32 typed
field occurrences at their exact locations, with original literals and normalization status;
raw `sourceText` is not returned in a table page. Open the private receipt or exact
`documentId + projectionVersion + rowKey` for the full business reading and citations. A native
workbook has sheet/range coordinates, while a page locator keeps visual band (`row`) distinct from
transcript line (`line`). Previous review identities and qualification rules are unchanged.

Run `python -B tests/integration/test_evidence_directory.py -v` against an automatically
isolated Compose project. Set `SPURS_TEST_SUBNET` only when an unused private subnet needs to be
specified. The test uses invented sources, not authenticated staging evidence.

To compare runtime payloads with the published OpenAPI response schemas, run
`python -B tests/integration/test_origin_vault_discovery_wire.py -v` with PowerShell 7.6 and
local Docker available. It exercises all seven collections, four provisional publications,
both directions of an explicit relationship before/after linking, and the private product
detail. A schema match does not certify the business values, coverage arithmetic or UX.

## Use the directory in the workspace

The Workspace dashboard uses one six-row material sample ordered by newest receipt.
A cost preview shows the observed value, its basis (unit cost or extended line cost),
the currency carried by that exact field when identified, and the source citation.
It is neither a workspace-wide total nor a conversion, and no second page is loaded.
An absent currency or cost stays unknown. Open Materials to browse the full collection. The
same page supplies the material-row indicator. Other observed catalog indicators
read a single bounded page each; a continuation marks the figure as a lower bound.
Issued passports have no workspace-wide catalog count.

Material value and origin evidence use the existing tracker request for one exact
native BOM receipt and one observed product revision. If there is no already
selected scope, a single eligible scope is opened only when the product page
proves it is the only one; otherwise the dashboard offers source choices and the
tracker. The value chart is shown only when a positive comparable material
denominator is complete. Regional, non-regional and unestablished origin remain
distinct; a missing denominator never becomes zero. The cost-basis date comes
from the native source, not the evidence evaluation date.

With no explicit start-page preference or incoming address, a private account
opens **Documents**. All seven side navigation links use this API in HTTP mode.
They sort and filter the full authorized collection; only the current page is
shown. Document titles are observed labels or a format-based fallback, not the
original filename. Use **Add document** if authorized; one submission opens its
own provisional business reading while processing continues. The separate
external OCR action still requires a deliberate choice.

Open an item to see the provisional document or exact physical row. Scope
directories can be addressed as `#/products?documentId=…` or
`#/materials?documentId=…&scopeKey=…`, where the scope key belongs to that
receipt. The directory never joins documents by filename, display label or
printed line number alone. **Product lines** remains the existing authorized
registered-line view at `#/products/lines`.

In **Certificates**, compare the declared origins as printed before opening
a row. Two declarations for the same part, supplier, lot and dates can report
different origins. The summary preserves distinct literals on each row, marks
conflicts reported by the reader, and distinguishes an unidentified summary
value from a finding about the whole original. It does not attest origin or
change coverage.

Within a row's **Compare cited values** disclosure, differences come before
matches. Both sides keep their own physical citations, including for fields
that agree. The order guides inspection, not eligibility or authority.

Browser Back or the named **Back to** link can restore filters, cursor and row
focus within the same signed-in tab. Private query text and cursor history
remain in bounded memory; they are not saved in the URL or browser storage.
If a previously visited cursor is no longer valid, return to the first page
without losing the filters. Direct visits without a navigation origin use the
safe Documents list. This is not durable cross-browser task continuation.

The bare private receipt and `/fiche` open the business result. The explicit
`/reading`, `/page/{page}`, `/cell?sheet=…&range=…` and
`/csv/{row}?column=…` addresses show source reading. A row opened from a
directory or a technical citation carries the exact projection and row key;
it does not authorize proof or treatment of a value as current.

Run `python -B tests/integration/test_workspace_business_directory.py -v`
for the real isolated Playwright journey. It uses only invented CSV and XLSX
sources and the local demo reader and administrator. The checks exercise
server filtering, cursor navigation, exact cited return, a receipt-specific BOM
scope and upload-to-result without writing proof or using a provider.
