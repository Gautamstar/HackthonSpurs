# Backend resources and error dictionary

The [technical catalog](../backend/Shared/HackthonSpurs.Resources/backend-resources.json) owns stable error definitions, configuration names, non-secret defaults, bounds, durations, service locations, wire constants and renderer settings. The backend hosts and document components consume a small shared assembly with no third-party packages. No resource file needs a runtime working directory or network lookup.

## Where a value belongs

| Value | Where to change it |
|---|---|
| Failure or warning | `Errors` entry: stable wire `code`, optional HTTP `status`. Titles and optional UI guidance live in the [public language catalogs](../backend/Shared/HackthonSpurs.Resources/locales). A job-only code does not imply an HTTP status. |
| Error returned by the private OCR reader | Mark `reader: true` and specify the **reader's** status, not the provider's raw status. The Worker accepts only the matching code/status pair. |
| Environment key, default, hard limit or timeout | `SettingNames`, `ServiceDefaults` or `Policy`. Existing runtime configuration still overrides configurable defaults; fixed safety limits are not new operator switches. |
| Service protocol, file format, conversion or log text | `Wire`, `WireFields`, `Media`, `FileFormat`, `RenderSettings` or `ResourceText`. Log templates must not contain document text, credentials or raw provider diagnostics. |
| Candidate field identifiers and proof vocabulary | `CandidateFields` and `CandidateLexicon`. Add source-label aliases only when their meaning and extraction scope are verified; this is not presentation copy or an approval policy. |
| Actual credential, connection string or deployment-specific override | Private environment/secret store or existing host configuration. **Never** add the value to the catalog. |

SQL and EF schema definitions, historical migrations, byte signatures, standard format specifiers, collection offsets and independent test expectations are not operator settings. Keep these structural literals with their owner. If a policy change affects a database constraint or public API, review the migration and contract separately; editing the catalog does not migrate a database.

## Public languages

Only public error and warning messages are translated. Each of
[English](../backend/Shared/HackthonSpurs.Resources/locales/en.json),
[Spanish](../backend/Shared/HackthonSpurs.Resources/locales/es.json) and
[French](../backend/Shared/HackthonSpurs.Resources/locales/fr.json) contains
the same stable keys: `messages` for safe titles, `uiMessages` for optional
action-oriented browser guidance and `unknown` for an unrecognized problem.
The generator rejects missing, duplicate, extra or empty translations.

For every public catalog problem, the API negotiates `Accept-Language` on that
request alone; regional tags such as `fr-CA` and `es-MX` use their supported
base. Quality weights and wildcards are supported. Without a match (including
an absent header), English is returned. The response advertises
`Content-Language` and `Vary: Accept-Language`. Status, code, error payload
shape, authentication, private reader protocols and logs do not change.
Do not translate the document itself or rewrite a persisted reading: project
known warning codes for display and retain any original observation as evidence.

## Diagnose a failed receipt

| Stored code | Meaning |
|---|---|
| `reader_credentials_rejected` | The gateway rejected server credentials; check server-side configuration, not the PDF. |
| `reader_request_rejected` | The gateway declined the page request. This is distinct from an authentication failure. |
| `invalid_reader_result` | An invalid or incomplete response was rejected; no partial transcript is published. |
| `reader_timeout` / `reader_unavailable` | The reader timed out or was unavailable. The resource change does not authorize a retry. |
| `reader_rejected` | No trusted, more specific cause is available. Do not infer the cause of an older receipt. |

The private reader returns only safe codes. The Worker checks the response type, size, status and an allowlist; unknown, duplicate, mismatched and malformed codes cannot enter a new receipt. Transient HTTP failures still use the existing retry policy. The Documents UI uses only the generated **public message subset**, never the server configuration. There is no new public endpoint or change to the receipt schema. Existing failed receipts are neither rewritten nor resubmitted.

## Make and verify a change

1. Update the technical JSON or the matching public locale entries as appropriate. Do not edit generated .NET or TypeScript bindings.
2. Run `python -B tools/generate_backend_resources.py` at the Git root. Python uses only the standard library; a normal .NET build uses the checked-in binding and does not require Python.
3. Run `pwsh -NoProfile -File tests/quality/Test-BackendResources.ps1`. It checks generated files, unique stable codes, inline C# string literals and direct numeric timeout/config defaults. Also run the class-size and OpenAPI checks.
4. Run the offline Worker and private reader harnesses and `python -B tests/integration/test_image_transcript.py`. The browser suite uses synthetic documents and a fake reader to check that a known cause survives all the way to the screen without private details.

## Verification snapshot (local working tree, 2026-11-27)

The resource check passed with 42 unique error/warning entries. Release build, both offline .NET harnesses, 50 OpenAPI response examples, frontend lint/build and the 200-line checks passed. Disposable integration runs: API 5/5, Worker 5/5, OCR/UI 8/8, semantic search 7/7 (browser suites share inherited cases). Empty Compose overrides were also tested with a synthetic credential and empty database; the API started with the catalog defaults and made no provider request.

The local SonarQube gate against the existing project baseline **did not pass**: new-code coverage 25.2% (80% required), one new issue (zero required), 0.0% duplication. The scan did not import browser LCOV or container coverage from sources whose hashes changed. Moving allowlisted internal HTTP destinations into resources does not encrypt that traffic. Do not infer release approval from the passing functional checks.
