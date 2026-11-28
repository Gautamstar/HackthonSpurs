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

**Mock document transport:** `npm --prefix frontend run dev` can use in-memory document receipts, but workspace authentication still requires the API. Without a backend, only the public synthetic passport is available. Reloading clears mock receipts. Products, Review queue and Passports are separate demo screens; they do not read these uploads. The public passport preview/QR is a synthetic demonstration, not a privacy, access-control or publication feature. They default to the committed synthetic sample. For additional **synthetic data only**, explicitly opt into a local override with `VITE_LOCAL_DEMO=true` in default development mode; local demo modules are not part of production builds. Vite can serve source files directly: signing in protects API data, not static assets. Do not put protected information in any frontend module, even a Git-ignored one. Never put secrets in `VITE_*` variables.

## Checks

```sh
npm --prefix frontend run lint
npm --prefix frontend run build
python -B tests/integration/test_document_ui.py
python -B tests/integration/test_image_transcript.py
python -B tests/integration/test_semantic_index.py
```

The browser smoke test requires local Docker, Python Playwright, Chromium and the web dependencies above. Set `SPURS_BROWSER_CHANNEL=chrome` to use an installed Google Chrome. It starts an isolated PostgreSQL/API stack and temporary Vite server, uses synthetic input, simulates a lost receipt, verifies replay and reload, seeds a separate warning example privately, and independently uploads the exact demo CSV and displays the real Worker publication. The image transcript suite runs the document Worker against a private test reader, checks single-click submission and document conversion, multiline text, idempotent replay and selection reset. The semantic index suite additionally exercises durable stage recovery, separate failures and the linked Search/reading views with synthetic services. None of these suites calls SPUR or imports challenge data.
