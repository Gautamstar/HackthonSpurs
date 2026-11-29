# Origin Vault S0 · independent synthetic baseline

**Observed:** 2026-11-29, QA, product revision
`c0ab391925fc1e0bcb45222e97869c1b0af9787d`. Disposable loopback Compose,
PostgreSQL, real Release API, workbook Worker, offline PDF Worker
(Poppler/Tesseract), isolated original files. Python 3.14.0, Pillow 12.2.0,
Docker Engine 29.6.1. No private data, direct database seeding, provider
credentials, external OCR, staging, or human acceptance. Product code unchanged.

## Source oracle

The [QA answer key](../../tests/integration/fixtures/origin_vault_oracle.json)
was recorded as physical cells, defined date, row/page regions, literal quotes,
explicit unknowns and numeric expectations before querying the product. The
[original generator](../../tests/integration/origin_vault_fixtures.py) never
loads the oracle or calls a backend. The two clean originals contain eight BOM
inputs on two unrelated product revisions and two scoped declaration rows
covering the same part but different supplier identities and lots. The
homonymous supplier names are **not** one supplier. The two ambiguous originals
contain old (expired) China vs current Mexico statements, absent expiration and
supplier ID, a differing lot, an unclassified assertion, two French input rows
separated by a repeated heading, absent currency/quantity, a scanned table,
a separate conflicting label and a crop. An address or unsupported text does
not establish origin. A blank isn't zero. Do not borrow fields across rows.

Exact baseline source SHA-256 hashes:

| Source | SHA-256 |
| --- | --- |
| invented-multi-bom.xlsx | `c5d6a357ddf0190ffbcfbc5c0468a5f57961382b6b81f4a60cb3562d4b5c863f` |
| invented-scoped-declaration.xlsx | `a313271bd7d1566a649dafadb60bbc72271dbc6b99f77266cce9f07df66b3f59` |
| invented-ambiguous.xlsx | `83763fba0c81deb5613545e5e77feb47308863d373be35de69179fdc862c0124` |
| invented-ambiguous-scan.pdf | `d8daa5dcbe60b83086767591a1e85fdc00273a1310d062b30a72e388c3ab48d8` |

The final PDF removed unsupported accented glyphs in raster **headings** before
the recorded run; no annotated values, coordinates or expected outcomes
changed. French workbook values keep accents. All PDF pages were reopened
via Poppler: readable table/label, deliberate clipping of the third-page field.
The PDF digest may vary across Pillow/zlib builds. Use a byte-identical
materialization for the baseline/candidate comparison.

## Pre-review reading and projection: AC01, AC02, AC08

| Source | Expected rows | Expected populated fields | Located technical reading | Exact cited candidate fields | Complete candidate rows |
| --- | ---: | ---: | --- | ---: | ---: |
| Clean multi-product BOM | 8 | 80 | 8/8 rows, 80/80 cells | 64/80 | 0/8 |
| Clean scoped declaration | 2 | 22 | 2/2 rows, 22/22 cells | 18/22 | 0/2 |
| Ambiguous workbook | 4 | 31 | 4/4 rows, 31/31 cells | 16/31 | 0/4 |
| Ambiguous scan | 3 | 9 | 9/9 exact case-insensitive tokens on the right pages | 2 ungrouped claims on p2, 0 on table p1 | 0/3 |

Measure exact cell, literal, expected semantic field and normalization. Cell
coverage is not OCR geometry; page token count is neither row association nor
artifact placement. For native workbooks, metadata/title cells are separately
checked (all 8 exact) and excluded from the field denominator. Data cell
denominators exclude blank fields and the repeated heading. A field miss is
missing or not exactly represented in this **candidate** API, not necessarily
absent on another API or in the raw reading. For example the manual-scope
tracker recognizes both BOMs; description and units were not credited as
exact generic candidates. Supplier text that is recognized is not an
identity merger.

- Both cases: `Completed` 4/4 across two workbook test groups and one PDF
  lane, all first attempt. Technically reported partial 0/4; fixture group
  partial/ambiguous 2/4. Failed 0/4. Each byte-identical upload replayed to its
  original receipt. Inventory listed exactly four IDs. All index states
  `NotApplicable`. Reader multipart 403 and anonymous result 401 on each.
- Clean case: 0 transcription, 0 reviews or explicit links to **read** the
  raw responses and legacy candidates. The single-collection inventory has
  only creation time, opaque receipt ID, MIME, state and OCR selection. The
  QA HTTP harness knew the receipt ID from upload and had to select the
  exact BOM/product/revision to inspect the tracker. This is **not** a
  discovered or uncoached journey.
- Ambiguous workbook: zero generic reading warnings; all fields from the two
  French `Nomenclature` input rows are absent in the candidate projection
  (11 nonblank fields), although preserved physically. Assertion revisions and
  start dates are also not exact candidate fields. An unsupported row must be
  represented or disclosed, not silently vanished.
- Ambiguous scan: generic unverified-record-boundary warning on each physical
  page. Page 1 produces no table candidates; page 2 has a lot and origin
  assertion without row context. Page 3 supplies no crop-specific disclosure.
  The OCR source token count does not justify associating under these conditions
  or automatically selecting one side of the contradiction.

## Coverage and decisions: AC04–AC06 baseline slice

R1 contains 7 comparable lines, 1000.00 CAD per finished unit with quoted cost
basis date 2026-11-01 at `SYNTH-ROTOR-01!A12`. Explicitly reviewed the R1 BOM
line from physical row 4 and declaration from physical row 2, then linked,
replayed the link and withdrew its origin assertion. No extracted value was
manually re-entered. Baseline required 13 separate reviews (5 known BOM keys +
5 declaration keys + visible origin, type and expiry), one reference creation
and one explicit link. Invoking the first reference with only product/line/part
returned 409 `product_source_unconfirmed`; two additional **known** workbook
keys are required for this fixture. Keep the safety property; don't count the
missing-key attempt as a failed trusted link or remove the gate to reduce clicks.

| Checkpoint | Documented origin (CAD) | Regional (CAD) | Unknown origin (CAD) | Coverage |
| --- | ---: | ---: | ---: | ---: |
| Before review | 0 | 0 | 1000 | 0% |
| After explicit review only | 0 | 0 | 1000 | 0% |
| After explicit matching source link | 689.80 | 689.80 | 310.20 | 68.98% |
| R2 after only R1 link | 0 | 0 | 120 | 0% |
| R1 after withdrawal | 0 | 0 | 1000 | 0% |

Link replay retained one source. Reader creation/link returned 403 and stale
expected-version review returned 409. Baseline tracker JSON `knownValue`
represents the subtotal of comparable costs, not documented origin (it remains
1000 even when origin coverage is zero). The stated next unknown is the
independent expected case answer: R1 input 20 costs 80 CAD after linking line 10.
This API probe does not certify discovery of that gap, as-of/date presentation,
comparison policy or RVC/CUSMA applicability.

## Rerun and gaps

From the Git root, use a new ignored output path. The QA runner logs sanitized
synthetic metrics; it does not report its exit code as acceptance. Set
`SPURS_TEST_SUBNET` only if automatic Docker pools are exhausted, choosing an
unused private subnet. The project has random test credentials and a unique
name; the registered teardown removed its containers, volumes, local tags
and network. No product service was stopped or replaced.

```powershell
python -B tests/integration/test_origin_vault_oracle.py -v
python -B tests/integration/origin_vault_fixtures.py .local/s0-sources
python -B tests/integration/origin_vault_baseline.py .local/s0-baseline.json
pwsh -NoProfile -File tests/quality/Test-ClassSize.ps1
git diff --check
```

Oracle consistency: 3/3 (all populated annotated native data cells/metadata,
blank positions + repeated header, independent Decimal arithmetic, separate
image-only PDF pages). QA runner exit 0. Class/size/layout check pass. Compare
candidate against **the same sources** at presentation/business-projection
and raw levels, including reported exceptions and kind, manual searches,
re-entry and required attestations. The legacy runner only measures the routes
shown; add a business projection and matched browser replay for the candidate.

Left open: rejected/canceled provider consent and packet-level egress
instrumentation, interrupted/retried jobs, authentication revocation and
pending-work resumption, all expiry/conflict/mixed-currency/zero-total
cases, original-file browsing and return, browser A–F (independent UX),
staging and human acceptance. These are not waived by successful S0 measurements.
