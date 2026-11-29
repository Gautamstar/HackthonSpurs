# Advisory audit agent

`POST /api/audit/suggest` is an administrator-only, off-by-default route that audits a
single claim against indexed evidence excerpts and returns advisory findings. It follows
the same gated pattern as [HS suggestions](api/README.md#workspace-controls-restored-after-pr-24):
no retrieved evidence means no chat call, every finding must cite a retrieved chunk, and
nothing is saved or published. Only explicit submissions search the workspace's eligible corpus: receipts previously authorized for SPUR
OCR. Native XLSX, CSV and PDF readings and the synthetic fixture remain local and are not indexed or sent.
An explicit search may send the query to the embedding service, and the chat service receives the claim
with matching authorized excerpts only when at least one is returned. See [semantic search](semantic-search.md).

## Model chain

- **Primary:** `spur-glm-5-3` (`Spur:AuditPrimaryModel`, default `spur-glm-5-3`)
- **Fallback:** `spur-gemma4` (`Spur:AuditFallbackModel`, default `spur-gemma4`), used only
  when the primary call fails (HTTP error, timeout, or unusable JSON)
- The response reports which model answered (`model`) and whether the fallback ran
  (`usedFallback`). Model IDs are verified against SPUR's live catalog; IDs drift, so
  re-check [SPUR's model catalog](https://ai.spuric.com/models) before changing them.
- Prompt-based JSON, not native tool calls: SPUR does not reliably enable auto tool choice,
  so the client validates each finding in code (kind enum, bounded claim/evidence length,
  clamped confidence, source indices must map to real retrieved hits) and drops the rest.
  Findings are capped at `Policy.MaxAuditFindings` (8).

## Configuration

| Setting | Env | Default |
|---|---|---|
| Audit enabled | `SPUR_AUDIT_ENABLED` | `false` |
| Primary model | `SPUR_AUDIT_PRIMARY_MODEL` | `spur-glm-5-3` |
| Fallback model | `SPUR_AUDIT_FALLBACK_MODEL` | `spur-gemma4` |

The audit lane reuses the chat gateway and key (`SPUR_CHAT_BASE_URL`, `SPUR_CHAT_API_KEY`),
never the OCR (`spur-vision`) or embedding (`spur-embed`) lanes. Enable it only with
explicit permission to send indexed excerpts to SPUR; use synthetic data for tests.

## Request and response

Request (workspace header required, administrator role):

```json
{ "claim": "100% North American supply chain", "topK": 8, "language": "en" }
```

Response: `{ "claim", "model", "usedFallback", "retrievedChunks", "findings": [...] }`.
Each finding has `kind` (`conflict`, `missing_evidence`, `mismatch`, `stale`), `claim`,
`evidence`, `confidence`, `reasoning`, `provenance: "ai_advisory"`, and `sources` with
`documentId`, `chunkId`, `sourceName`, `locator`, `matchScore`. A human still approves
every fact in Review; a finding is evidence to check, never a verdict.

Errors: `audit_chat_not_configured` (503, disabled), `audit_suggestion_error` (502, both
models failed), plus the standard search/auth problems.

## Frontend

Administrators see an **Audit a claim against indexed evidence** panel in Documents →
Search tools, below semantic search, and an **Audit claims** card on each product line
detail (Products → a line), pre-filled with an editable question about evidence for or against Canadian origin,
not a declaration about the line. Opening the card sends nothing. Both forms describe the
external transfer and require explicit submission, then render findings with kind, evidence, confidence, model/fallback
status, and source links back to the receipt. When the agent is disabled the panel reports
unavailable instead of inventing a result. Readers never see the panel (the endpoint is admin-only).
