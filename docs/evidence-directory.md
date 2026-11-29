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
