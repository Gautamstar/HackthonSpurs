# Private work continuation

Use the existing authenticated same-origin workspace. This is a private navigation pointer per
administrator account, not a review decision, evidence link, owned original or public bookmark.
Opening a row or reading the pointer does not save or change it.

## Read and save

`GET /api/workspace/continuation` has no account selector. The existing session determines
the account and current role. The response is private and not cacheable. It has exactly one
version and one state:

| State | Meaning |
| --- | --- |
| `empty` | No selected work. `target` is null; version is zero before the first save and remains monotonic after a clear. |
| `ready` | The saved exact target is still available. `target` contains only the navigation selectors below. |
| `unavailable` | A saved target no longer resolves at this current generation or review version. `target` is null; version remains valid for clear or explicit replacement. |
| `read_only` | The authenticated reader cannot view or manage an administrator work pointer. Always returns version zero and null target, including after demotion. |

`POST /api/workspace/continuation` requires the administrator policy and
`X-Workspace-Request: 1`. The strict JSON body has `operationId` (nonempty UUID),
`expectedVersion` (the last **GET** value) and a **required** `target` object or
explicit null to clear. A missing member does not clear work. Do not include an actor,
URL, cached text, state or source hash. Request bodies are capped at 4 KiB. For example:

```json
{
  "operationId": "10000000-0000-4000-8000-000000000001",
  "expectedVersion": 0,
  "target": {
    "kind": "exception",
    "documentId": "10000000-0000-4000-8000-000000000002",
    "projectionVersion": 1,
    "rowKey": "Nomenclature/4",
    "issueCode": "missing_fields"
  }
}
```

A successful POST returns `200 {"version":1}` for this illustrative first operation.
The server retains the fingerprint and original acknowledgement of the exact operation,
not any previous target. Retrying it after a replacement/clear returns the original
acknowledgement and never restores the old target. Reload GET before updating the UI head.
A different payload with the same operation UUID conflicts within the same account, and
a new operation using a stale expected version fails without changing the pointer.

## Exact selectors

- `row`: the current exact document/projection/physical row. This checkpoint supports continuing
  an explicit inspection of any current non-header row without certifying or adopting it.
- `exception`: also supply the actionable `issueCode` stamped on that exact row. A reason
  on a different row, a document-level warning with no row, and unsupported review authority
  cases are not stored as a row exception.
- `review`: also supply the exact `assertionId` from the current review projection and its
  `assertionVersion` (zero for unreviewed). The source must be located on the selected workbook
  row/block or on a precise OCR physical fragment and line. A page-only legacy label does not
  establish a row match. A changed review version or a settled action is not current work.

Non-applicable optional members may be omitted or null on input; they are omitted in a returned
target. The server stores the technical result fingerprint and compares it on own reads; it
never selects a different row or reveals stale identifiers on an unavailable GET. Keep an
explicit user-requested deep link separate from any saved pointer; do not override it silently.
After fresh admin sign-in, consult GET from the private workspace and offer the exact current
target. No bookmark token, content or credentials belong in browser storage.

## Problems and persistence

| Status | Safe code |
| --- | --- |
| 400 | `invalid_work_continuation_request` |
| 401 | `authentication_required` |
| 403 | `forbidden` (reader POST) or `workspace_request_required` (request marker) |
| 409 | `work_continuation_version_conflict`, `work_continuation_operation_conflict`, `work_continuation_target_unavailable` |
| 413 | `work_continuation_body_too_large` |
| 503 | `service_unavailable` for a database outage, not no work |

The API's forward-only migration `20261129111000_WorkContinuation` creates empty
`workspace_work_continuations` and `workspace_work_continuation_ops` tables. The existing
account-writer fence and exact session row lock order the authenticated write against access
changes and logout. The exact receipt is locked while validating its publication and review
version. The private head and idempotency acknowledgement append are atomic. The journal
does not retain old targets. Clear erases the current coordinates/fingerprint, preserving the
version; prior evidence and review rows are untouched. Roll back application binaries without
dropping either table. No migrations or tests should target shared staging without a separate gate.

Run the offline Application checks and `python -B tests/integration/test_work_continuation.py -v`
for the isolated real PostgreSQL/API/Worker tests. A browser walkthrough still needs to prove
route behavior after fresh sign-in and an uncoached operator outcome.

## Continue work in the private workspace

An administrator may use **Save for later** on an exact current row. The
selection defaults to that row; an exception must be chosen from the actionable
reasons actually reported on it. Saving replaces that account's previous
saved task and does not review, link or otherwise adopt the evidence. Reader
accounts do not get the control. Opening a row, leaving it or signing in never
saves it automatically.

When present, **Continue work** on Documents or Workspace shows the saved
target kind (and the exception reason if available). The button checks the
server again before opening the same target. It does not change an incoming
receipt or assertion address automatically. If the saved work changed,
disclose the latest state and have the operator choose again; if it became
unavailable, do not reveal stale selectors or choose a replacement row. An
exception opens its exact versioned row with its verified reason displayed.
A saved review opens the exact assertion ID in the existing review route.

An uncertain save offers a retry of the same UUID, payload and expected
version. An authoritative rejection requires manually reloading the saved
state before taking a new save action. The client never rebases and submits an
old action automatically. After acknowledgement or an idempotent replay, GET
verifies the currently saved target rather than treating the receipt as its head.
No credential, copy of evidence or continuation pointer is written to
browser storage by these views.

`python -B tests/integration/test_work_continuation_ui.py -v` runs the real
isolated browser flow with invented records and accounts. It exercises fresh
login, exact issue/row and citation return, an unrelated administrator and reader,
a stale review, and retry after a committed server response is lost (without
faking the server write). This is technical verification, not human acceptance.
