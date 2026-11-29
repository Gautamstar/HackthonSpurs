# Provisional document observations

A successful technical reading and the business rows derived from it are separate
publications. The observation lane consumes only the stored, version-matched
reading. It never opens an original, calls a provider, edits a legacy assertion
or writes review, evidence links, reliance decisions or public passports. A
successful extraction is **not** an attestation, compliance status or evidence of
certificate applicability.

For an isolated OCR row such as **Article**, the list and its selected detail
can show both the exact text that was read and that no associated value was
verified **on that row**. Follow the adjacent page and row citation to check
the original evidence. This notice does not classify the text as a part number,
diagnose a cropped document, or require an attestation. A value in another
row is neither attached nor declared missing.

## Lifecycle and recovery

- The leased technical publication and new projection run are written in the same
  PostgreSQL statement. Only a successfully fenced technical result is eligible;
  a retry or failed reading never creates a run. The source fingerprint is
  SHA-256 over the database's UTF-8 JSONB text, not the original-file digest.
- The provider-free worker leases one version-specific run with a random token
  and database-issued deadline. Provisional extraction happens outside database
  locks. On publish, the adapter checks the live token, deadline and exact source
  fingerprint, then inserts the rows and fields and marks the run terminal in
  one statement. A crashed worker's lease may be reclaimed; a lost lease cannot
  overwrite a later attempt. A contradictory fingerprint is reported as
  unavailable, with no rows published from the changed snapshot.
- A bounded reconciliation sweep handles results published by old workers.
  Its per-version cursor walks the existing receipt primary key, including
  receipts not yet complete, within a captured high-watermark. Each batch looks
  at up to 64 receipt IDs and queues only completed results not already tracked.
  Concurrent sweepers skip the owned cursor. A later pass catches receipts
  completed behind the cursor. A complete pass waits five minutes before the
  next pass. Neither repair nor retries reopen originals or submit OCR.
- Queue state (`queued`, `processing`, `terminal`) is separate from outcome
  (`available`, `partial`, `unclassified`, `unavailable`). Preserve run counts,
  safe issue codes, row issues, literal values, normalization status, and exact
  location. A completed technical reading without a terminal run is not an
  empty result. Any new read path must be private, read-only, and bounded by
  generation and receipt before paging; it must not enqueue a missing run.

The SQL-owned `document_observation_runs`, `document_observation_rows`,
`document_observation_fields` and `document_observation_sweeps` start empty
except for the v1 sweep cursor. Child keys include receipt ID and projection
version. Row keys denote source coordinates, not trusted entity identity;
fields keep the row's physical order and retain independent values even when
the semantic field names are equal. The scope and kind indexes serve future
directory queries without making a supplier name or provisional scope
authoritative. Runtime reconciliation, not the startup migration, populates
the ledger. No existing table or EF model mapping is rewritten.

## Local and hosted operation

The native workbook process also polls observations by default. Set
`Observations__Disabled=true` on that process when a dedicated service owns
this activity, or to pause observation work while technical readers remain
available. Set `Observations__Worker=true` to run the provider-free service
with only a database connection; it needs no `Storage__Root`, original volume,
object credentials, reader endpoint or OCR settings. Never set both flags on
an intended active dedicated service. The existing Worker `fixture` image
contains everything needed for this service.

Apply the API migration before starting new worker images. If staging uses
different migration and runtime principals, verify the actual database allows
run/row/field/cursor writes and the source-row lock used by final publication
in a disposable compatibility rehearsal. Do not grant bucket or provider
access to the dedicated worker. The app rollback is to compatible binaries
with observation workers disabled; retain the ledger, source results, and old
review/decision history. No automatic Down, destructive cleanup or reassignment
of historical review IDs is part of this change.

## Disposable verification

Run `python -B tests/integration/test_observation_projection.py` in a worktree
containing the approved parser and persistence code. The test builds the old
API/Workbook images from the fixed preparation SHA, admits a synthetic workbook,
then verifies the still-populated database after the current API migration.
The second case uses two unmounted projector workers, synthetic expired leases
and a corrupted pinned source digest. It compares cited fields, retained source
digests, attempt exhaustion, idempotency and restart behavior without using a
live database or original. Set `SPURS_TEST_SUBNET` to an unused private test
subnet if the local Docker address pool is exhausted.

Read [the private inspection contract](api/README.md#inspect-the-private-business-result) and the [paired SQL and protected-original recovery rehearsal](operations/origin-vault-s1-recovery.md). Local recovery is not evidence of a hosted restore point.

## Single-item invoice extraction and recovery

For a stored one-page, single-fragment invoice, an explicit invoice title and number plus a named supply section can identify **one provisional material**. Label/value pairs must be printed together with supported delimiters. Every value retains its literal and its own physical line citation. The lot can be absent. A printed invoice total is attributable to this item only with matching currency and an exact quantity-times-unit-cost reconciliation. Duplicated or ambiguous item boundaries and multipage inputs do not trigger this rule. A declared country is not a certificate or an approved origin relationship.

For native PDF invoices with supplier and buyer columns, stored word boxes must reproduce the transcript in order and separate both parties and the item values. Unknown or misaligned body lines are not joined by proximity. The same arithmetic, currency and citation checks apply.

Two single-page SPUR invoice layouts also support a guarded single merchandise line: the Spanish/English seven-column item table and the French article table. The number must agree with the labelled invoice header, currency and units must be printed, and the quantity times unit price must equal the line amount exactly. An explicitly labelled French freight charge is not merchandise. Wrapped identifiers keep their original OCR spacing. Summary, freight and tax amounts are never substituted for the line amount.

New projections use the usual database-only observation worker. For a previously terminal **unclassified** receipt or the exact same already recovered **partial** invoice, an operator can run the updated Worker image once with the command below, using its existing PostgreSQL runtime credentials on the private database network. The command is not an HTTP API: supply **no** storage mount, model credentials, document bytes or OCR endpoint. Do not rerun admission or the technical reading.

```text
dotnet HackthonSpurs.Worker.dll refresh-invoice <receipt-uuid>
```

Exit 0 means a single cited item was appended to an exact original prefix, or the existing identical partial projection was promoted without rewriting any item. A complete single-item invoice with independently located fields and reconciled currency and amounts may become **available**, even with retained non-blocking OCR layout notes. Other missing fields, contradictory values or actionable warnings remain partial. Availability is a processing outcome, not an approval of the item or declared origin. Exit 3 means ineligible, already up to date, or inconsistent: nothing changed. Exit 2 indicates an invalid argument. Database/runtime failures are not success. The transaction checks the source fingerprint, generation, reader, warnings, ordered rows and fields. Existing keys, source JSON, unrelated receipts and approvals remain untouched. This is not a general overwrite mechanism.

Tests: `dotnet run --project tests/application -c Release` exercises the format and negative cases. Set `INVOICE_TEST_POSTGRES_CONTAINER` to an authorized local PostgreSQL test container and run `python -B -m unittest discover -s tests/integration -p test_invoice_refresh_guards.py` for atomic/idempotent guard checks (temporary tables only, rolled back). Verify the real receipt through its authenticated materials directory and fiche; the reading attempt counter and immutable result fingerprint must stay the same.


On an isolated, idle workspace only, run `dotnet HackthonSpurs.Worker.dll repair-invoice-supplier <receipt-uuid>`
to correct a previously projected buyer heading mistaken for the supplier in a bounded two-column Markdown role table.
First retain the exact old field and verify the reading remains unchanged. The command requires the immutable source
fingerprint, the complete predicted old projection, and no review, product proof or work-continuation references.
It changes only the provisional supplier literal, normalization and source citations in that receipt. Exit 0 means
one field changed; 3 means no safe change was found, including replay after a successful repair. It never invokes OCR.

For a recognized single-item invoice, the fiche shows the one published material in its article table. Raw transcript lines and physical observation counts are not additional articles; the original reading and individual field citations remain accessible. Other document types keep their paged results.

The Products / Articles landing tab lists cited invoice material rows with a link to each original upload. A PDF and image of the same invoice remain separate sources. Products and revisions is a separate linked tab; a part number alone does not create a product revision. Both views use the existing read-only directories, without rereading documents.

In an authenticated upload passport, an otherwise unresolved grouped quantity can be displayed as an integer when its cited OCR table prints a positive unit price and an exact same-currency line amount whose multiplication agrees in integer cents. The draft reads only the saved result matching the projection fingerprint; it does not assign a unit, use an invoice subtotal, alter the publication, or call OCR. Previously issued buyer selections retain their original fields.

The private passport index lists uploads, not merged product codes. Reading status and passport status are separate columns. A private draft requires a cited material at the same projection. When the bounded material lookup is incomplete or unavailable, the index does not infer that a passport is absent. Opening a draft loads the actual receipt-scoped materials.

The authenticated receipt view uses the sample passport layout, not sample values. Operators can include or exclude located fields in a private buyer preview. The private QR and its copy/open actions appear above the field list and reference that selection on the same upload. The field editor and buyer preview appear side by side when the passport has room for both; on narrow screens the preview follows the fields. Source citations stay beside the values without repeating a verification badge on every field; neither displaying a draft nor changing its preview publishes data, verifies origin, or confirms a tariff code. The upload passport omits the HS section unless its material has a single cited, valid code explicitly labeled as confirmed in the source (for example, a “Confirmed HS code” column). This is a statement made by the document, not an independent ruling. Ordinary or suggested HS columns do not activate the section. Workbook preparation links still open the pinned workbook product.

### Source-only headers and tabular registers

For native single-page PDFs without an earlier business record, a unique supported heading plus an explicitly labeled reference or ISO date in the same header yields a cited source row. This includes invoices, orders, packing slips, quotations and selected technical certificates or engineering forms. Conflicting identifiers or headings, bare mentions and unrecognized layouts cannot label an item. A typed header is partial and creates neither a material nor proof of origin.

Known native register and export layouts require a unique contiguous set of explicit column headings. Rows preserve the printed header and value coordinates. An unusable identity terminates the table. A country in an address is not a declared origin, invoice register totals are not component costs, and ERP parent/revision and component records are provisional, not approved Tracker links. Unknown layouts retain their original text.

### Single-page printed bills of materials

For a recognized printed BOM with a **BOM Details** section, the reader of the saved publication can recover the Item, Description, Qty, UoM and Supplier columns. Local OCR uses the stored word positions; the SPUR path can use an explicit pipe-delimited table. A wrapped description is joined only within its own component. Published components keep their cited printed values, including letter-only part codes; the projector does not fix a possible OCR typo by copying another receipt. Source text and uncertainty remain available in the fiche. The article list opens on material rows when printed components are detected.

New readings use the normal observation worker. For an existing terminal receipt, a local operator can run the following one-receipt maintenance operation inside the updated worker using only its private database connection:

```text
dotnet HackthonSpurs.Worker.dll refresh-printed-bom <receipt-uuid>
```

The operation appends missing component rows only when the stored reading fingerprint and original observations match. Replaying it does not send a document or schedule OCR. Exit 0 means rows were appended; 3 means there was nothing safe to add. The saved original, reading, earlier row keys and review decisions are unchanged. Re-uploading is a separate operation with a separate receipt.

A single-page printed BOM with an unambiguous, supported table can also expose each part identifier in the existing receipt review. Correct a misread identifier only after comparing the original, with a reason. Decisions are tied to the receipt, exact row, source literal and assertion; similar codes are not auto-corrected. The private fiche and passport distinguish a correction from the OCR literal. Previously pinned buyer links keep their original selection; a new link can include the reviewed identifier. The stored reading remains unchanged.
