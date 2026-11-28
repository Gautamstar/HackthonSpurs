# Track 2 evidence reference · QA contract v1

This is an offline, manually authored **answer key** for one product line. It is
not an API/reader payload, an upload policy, an extractor or a regulatory
decision. The [technical ReadResult contract](api/README.md) is unchanged. A
completed reading—even one with no warnings—does not prove a value is present,
correct or attributable to the line.

## Reference pack

Use the [synthetic manifest](../tests/contract/evidence_reference.synthetic.json)
as the example and the [offline verifier](../tests/contract/evidence_reference.py)
as the executable contract. The JSON object has four required members:

| Member | Meaning |
|---|---|
| `version` | Integer `1`. Changes to this answer key do not change ReadResult. |
| `case` | One reviewed BOM line: `productId`, `lineId`, `partId` are required strings. Use explicit `null` for an unknown `lotId` or `supplierId`; do not invent keys. |
| `sources` | An object keyed by unique local source IDs. A source has a `fileName` basename, lowercase hex `sha256` of the exact original bytes, curated `format` (`pdf`, `png`, `jpeg`, `xlsx`, `html`), separately reviewed `documentType` and `relevance`, and `join` (located keys and quote, or `null`). For a saved HTML snapshot include `snapshot` with its source `url` and actual `observedOn` date (YYYY-MM-DD). The verifier never fetches it. |
| `expectations` | A list of controls with unique `id`, `field`, `status`, `expected`, `reason`, and located `evidence`. Repeating a field in different controls is valid when the source or question differs. |

An evidence item names a `source` ID, a `locator`, a literal short `quote`
(or `null` where there is no quote), and `observed`. Both `expected` and
`observed` are either `null` or `{"value": "…", "unit": "…"}`. Preserve
decimals and code punctuation as strings; write the actual currency or unit.
Use `"unit": null` only for non-measured values such as an HS suggestion.
The quote preserves source spelling; for adjacent worksheet cells the example
joins their literal contents with ` | `. A blank is not zero. A value without
its required unit is not support for a quantity.

### Locate and attribute

- PDF and image: `{"page": 1}` is the one-based original page (standalone
  images have page 1). Optional `region: [left, top, right, bottom]` coordinates
  run from 0 to 10,000 across the page as displayed upright, with the origin at
  the top left. A crop/band is not a page. Omit the region if its bounds are
  not defensible; identify the whole page instead.
- Native XLSX: `{"sheet": "Demo", "range": "F2:G2"}` identifies the original
  worksheet and uppercase A1 cell or ordered rectangle within XLSX limits. A
  printed workbook page cannot establish a cell citation. Inspect native
  workbook contents for this control; do not recalculate or follow links.
- HTML snapshot: `{"line": 4}` identifies the one-based line of the saved
  snapshot, not the current web page. Its URL and observation date are source
  metadata, not evidence that the statement is true or still current.

`format` records the kind of original, not whether any upload route accepts
it. `documentType` classifies what it is (for example a supplier invoice);
`relevance` records its relationship to this exact case line:

| Relevance | Rule |
|---|---|
| `matching_line` | Located keys explicitly agree on product + line + part **or** part + lot + supplier, with no conflicting known key. |
| `different_line` | At least one located, known key conflicts. Same part and supplier on a different lot do not transfer the price. |
| `unconfirmed` | Too few evidenced keys; a supplier name alone is not a join. Keep a partial, located join when one exists. |
| `irrelevant` | The document does not address this line; `join` is null. It can still be a valid document of a supported format. |

Use the exact reviewed identifiers in `join.keys` and preserve original
spelling in the join `quote`. Do not populate missing source keys from the
case. A join makes a claim attributable, not substantiated. Nonmatching
sources can document `not_applicable` controls without producing facts; they
cannot support, conflict with or establish absence for this line.

### Expected verdicts

| Status | Required interpretation |
|---|---|
| `supports` | One or more located, quoted observations match the expected value **and unit**. |
| `conflict` | At least two distinct located observations give distinct candidates for the same field and basis. Keep each value and citation; expected is null. |
| `absent` | The relevant original scope was legible and inspected; no claim is present. Cite searched pages/ranges, with contextual quotes only if useful. |
| `unreadable` | There is a relevant area but the value cannot be read. Cite the area and only quote visible text. Do not treat a crop, failed read or illegibility as a verified absence. |
| `unknown` | A legible source explicitly says it does not know. Cite that literal assertion, not an inferred value. |
| `not_applicable` | The question does not apply to this source/line relationship. Cite the source and explain why; this is not a product fact. |

For the four abstentions (absent, unreadable, unknown and not applicable),
both expected and observed are null. Absent/unreadable/unknown remain
different outcomes. These statuses record controls on originals; infrastructure
errors such as failed uploads, timeouts and missing receipts are separate.

## Reproduce the invented case

From the repository root; no server, provider, Python dependency or Office
installation is needed. The generator refuses to overwrite existing files;
choose a new ignored directory for each materialization.

```powershell
python -B tests/contract/test_evidence_reference.py -v
python -B tests/contract/evidence_fixtures.py .local/t1-synthetic-fixtures
python -B tests/contract/evidence_reference.py tests/contract/evidence_reference.synthetic.json .local/t1-synthetic-fixtures
```

Reopen `bom.xlsx`, sheet `Demo`: A2:E2 is the line identity and F2:G2 is
0.125 kg. `invoice.pdf` page 1 gives the matching line 12.50 EUR; page 2
suggests 7318.15 and gives only a supplier address, not manufacturing origin.
`label.png` has the same line keys, 7326.90 and an obliterated origin value.
The saved website explicitly says origin is unknown. The numbered PDF and the
other-lot invoice yield no fact for this line. The tests inspect the generated
PDF text streams, worksheet cells, PNG regions and saved HTML lines; they do
not invoke OCR or prove OCR geometry/accuracy against other originals.

## Use with an authorized private case

1. Select one product line, its BOM, relevant supplier evidence and a dated
   website snapshot if authorized. Keep the pack, its digests, originals,
   names, excerpts and outputs in an access-controlled ignored location; use
   the public fixture only for version control. Do not send the private pack
   or excerpts to a provider without separate authorization.
2. Open the originals, calculate SHA-256 from the unchanged bytes, transcribe
   only what is visible and state why any join or expectation abstains.
   Save the manifest separately; use the verifier against that local
   manifest and its original-files directory. Keep originals read-only.
3. Have a second reader reopen the same hashed originals and record their own
   page/region or sheet/cell, excerpt, value/unit and status before comparing
   with the answer key. Record disagreements or untested controls privately;
   later compare actual API results by receipt without overwriting the
   recorded expectations. A valid manifest and matching hashes show
   structural consistency and original-byte identity, **not** literal
   citation accuracy or truth. The verifier does not parse private originals
   for content or adjudicate disagreement.
