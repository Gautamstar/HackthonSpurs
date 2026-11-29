# Origin Vault · Local frontend

Use Node 22.12+ or 24 and the committed npm lockfile. Start the API and PostgreSQL using the [root runbook](../README.md#run-locally). From the repository root:

```sh
npm --prefix frontend ci
npm --prefix frontend run dev:api
```

Open the printed loopback URL and sign in with a [provisioned workspace account](../docs/workspace-access.md), then select **Documents**. In **Local API** mode, the Vite development server forwards `/api/` requests to the loopback API (`API_PORT` from the root Compose environment, default 5080). Do not enable LAN access. No CORS change, credentials in browser code or public endpoint is needed.

1. Select a synthetic PDF, XLSX or CSV and upload it. A receipt link identifies this operation. A retry after a lost response reuses the same file and key while the form remains open.
2. Bookmark the receipt link. Navigate away or reload it to resume polling **without uploading again**. Keep a link for each file. No file bytes are stored in browser storage.
3. Enable the [SPUR document Worker](../docs/spur-ocr.md). Select a supported document and click **Send to OCR**. No checkbox is required. Read the transcript or warning for each printed page next to the upload form.
4. With the [semantic index worker](../docs/semantic-search.md) enabled, wait for the independent index status. Open **Search this document** or the **Search** workspace, submit a query, and follow a hit to its page transcript. There is no second upload or indexing form. The explicit query can be sent to SPUR; similarity is not an evidence decision.
5. With default Compose, **Upload document locally** reads XLSX as [native workbook evidence](../docs/api/README.md#native-workbook-evidence), including exact A1 cells and stored values. Local PDF and ordinary CSV stay **Queued · Attempt 0**; the [synthetic Worker profile](../README.md#run-the-synthetic-worker-demo) reads the exact demo CSV. The view handles terminal failure and displays original locators without deciding origin or CUSMA eligibility.

6. Follow **Review this receipt** or paste its ID into **Review queue** in any signed-in browser. Open an assertion to see its complete source citation and saved history. Administrators can accept, correct, reject, or leave it unresolved. Readers can inspect but cannot submit. Navigate to the receipt's **Reviewed receipt evidence** or **Receipt review gaps**; those panels do not attach values to the sample BOM or publish them.

7. In private **Products**, open **Product value tracker**. Pick a completed native BOM from the paginated workspace inventory, optionally add a separate costing workbook, then select the exact product and revision printed in the BOM. The result address can be reopened after signing in from a new browser. Follow input, cost, origin and documentary HS citations to the existing Documents and Review screens; use the linked product line to inspect origin and HS comparisons. The workbook's HS suggestion is not a reviewed or final classification. Origin-evidence coverage (regional and non-regional) and regional-evidence coverage share the complete comparable BOM material cost per finished unit as denominator, not the separate finished-unit standard cost. Unknown values are not treated as zero; the screen is not an RVC calculation, an origin determination or a certification.

**Mock document transport:** `npm --prefix frontend run dev` can use in-memory document receipts, but workspace authentication still requires the API. Without a backend, only the public synthetic passport is available. Reloading clears mock receipts. Mock uploads, heuristics and fixture decisions are for synthetic testing only. The HTTP workspace exposes the synthetic review queue explicitly and never imports earlier local decisions. The public passport preview/QR is a synthetic demonstration, not a privacy, access-control or publication feature. For additional **synthetic data only**, explicitly opt into a local override with `VITE_LOCAL_DEMO=true` in default development mode; local demo modules are not part of production builds. Vite can serve source files directly: signing in protects API data, not static assets. Do not put protected information in any frontend module, even a Git-ignored one. Never put secrets in `VITE_*` variables.

## Private workspace controls

The **Documents** dashboard shows indexing availability and recent receipt status. An accepted upload is not a completed reading or index. Its upload panel reports acceptance only after receiving a receipt; **Send to OCR** does not retry in local mode if OCR is disabled. When a receipt is verified, **Inspect index excerpts** includes **Open original**, a same-origin, authenticated download. The separately configured legacy storage panel is available only to administrators and does not list the protected receipt-originals bucket.

The administrator **Passports** screen can request advisory HS code suggestions explicitly. An unavailable provider returns an error, not a synthetic result. A confirmation stays in the authenticated workspace view's memory only; leaving the workspace, signing out or reloading clears it. Private HS suggestions, source links and confirmations never appear on the synthetic public buyer link.

## Workspace language

Use the **EN / FR / ES** buttons in the signed-in top bar or **Language** in the sidebar account panel. Both controls switch the same account preference between English, Español and Français. The choice applies immediately without remounting the page, clearing a form or resending a request. It is saved under the verified user ID in this browser only. Login and accounts without a saved choice use the first supported browser language (English fallback). Private browsing without available storage still works for the current session. The browser's own native file picker and form-validation chrome follow browser/OS settings.

| Area | What is localized |
|---|---|
| Shell, account and settings | Navigation, document titles, accessibility text, help, account management, dates and appearance controls. |
| Documents and search | Upload actions, safe errors, receipt states, warning summaries, search controls, index and excerpt actions. Every API request from the workspace carries the active language in `Accept-Language`. |
| Product and review | Product evidence controls, materials and cost table headers, review actions, supplier requests and certification form labels. |
| Passports and buyer access | Sharing controls, buyer preview and public UI, access management and activity controls. Synthetic buyer links contain only the language code in addition to the original sharing parameters; never the workspace identity or its storage key. |

Author application text with stable keys in [English](src/i18n/en.json), [Spanish](src/i18n/es.json) and [French](src/i18n/fr.json). Keep placeholders such as `{0}` in every language; their order may differ. Use the generated backend dictionary for safe messages by code, rather than copying its text into these catalogs. Preserve uploaded text, filenames, account names, product evidence, raw locators, historical audit entries, and the original content of reader warnings. They are data, not UI copy. Machine identifiers and values stored in drafts, API payloads and URLs stay stable across languages.

## Checks

```sh
node --test frontend/tests/locale-catalogs.test.mjs
node tests/quality/test_ui_copy.mjs
npm --prefix frontend run lint
npm --prefix frontend run build
python -B tests/integration/test_document_ui.py
python -B tests/integration/test_receipt_review_ui.py
python -B tests/integration/test_workspace_pr24_ui.py
python -B tests/integration/test_image_transcript.py
python -B tests/integration/test_semantic_index.py
```

The browser smoke test requires local Docker, Python Playwright, Chromium and the web dependencies above. Set `SPURS_BROWSER_CHANNEL=chrome` to use an installed Google Chrome. It starts an isolated PostgreSQL/API stack and temporary Vite server, uses synthetic input, simulates a lost receipt, verifies replay and reload, seeds a separate warning example privately, and independently uploads the exact demo CSV and displays the real Worker publication. The image transcript suite runs the document Worker against a private test reader, checks single-click submission and document conversion, multiline text, idempotent replay and selection reset. The semantic index suite additionally exercises durable stage recovery, separate failures and the linked Search/reading views with synthetic services. None of these suites calls SPUR or imports challenge data.

The receipt review browser suite uses Playwright and a temporary loopback Vite instance but needs no database, Docker or provider. It intercepts same-origin requests with invented T6 responses to exercise receipt and citation links, role-gated review, stale and retried decisions, history pagination and tracker gaps. Use the backend candidate-review integration suite and separate private acceptance to verify actual persistence and original-file controls.

The workspace compatibility browser suite also runs without Docker. It checks that the new document panel keeps retries and language changes separate from acceptance, links semantic hits to the exact reading page, and never includes confirmed private HS evidence in a public buyer preview.
