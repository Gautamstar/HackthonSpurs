# Origin Vault · Hybrid implementation review

**Decision requested:** review the running **local** implementation of proposal C. This is not a deployment or a usability certification.
**Preview:** [Workspace](http://127.0.0.1:48172/#/workspace) · [Documents](http://127.0.0.1:48172/#/documents) · [Products](http://127.0.0.1:48172/#/products). Use the synthetic local accounts in the [project README](../../README.md). The invented engineering BOM and declaration are ready to read; neither is approved or linked in the preview.

## Scope and sources

Independent branch `feat/local-hybrid-ux`, audited at `669a661` and fast-forwarded to `origin/main` at `e8c03b0` before PR validation (identical base trees). The existing uncommitted product brief, specialist role, audit and design assets were preserved. No backend, API, deployment configuration, database schema, authorization policy or eligibility calculation changed. No document was sent to a provider. Browser, HTTP and database results below are local and synthetic, not a rerun against staging or the sponsor originals.

The inputs were the working [product brief](../../PRODUCT.md), local audit, comparison and approved Hybrid boards, [Track 2 requirements](../track-2-roadmap.md) and [evidence rules](../product-proof.md). The standalone requirements traceability, Hybrid recommendation and comparison matrix were consulted in the existing external-review archive. Product Design supplied the approved flow/layout reference; Impeccable was used for disclosure, copy, interaction and motion; UI/UX Pro Max for hierarchy, mobile reflow and focus. The project-native **ux-specialist** reviewed the checkpoints independently of implementation; the principal adjudicated recommendations against the evaluator's instructions and existing contracts.

## Incremental results

| Phase | What changed | Verification and review disposition |
|---|---|---|
| 1 · Foundations | Local upload is the default for the supported PDF/XLSX/CSV path. External OCR is a separate non-submit button, named and described for the selected file only. No selection, Enter, retry or local failure upgrades the request. The Review form distinguishes a saved source decision from linking; four decisions have equal weight. Sample access/settings are labelled. Closing the mobile drawer removes it from focus order. | Frontend tests, five receipt-browser cases, two compatibility cases, desktop/mobile walk. Reviewer questioned Accept parity based on the mock; the external evaluator's explicit instruction takes precedence. Added explicit drawer close, focus loop, background inertness and Escape return rather than hiding the menu visually only. |
| 2 · Workspace & navigation | Four first-level work areas. More workspace tools groups investigation, sharing and administration; secondary deep links expand the group. Existing routes, roles, search shortcut, locale and theme controls remain. The overview counts only receipts on the first returned page and fields on one identified recent completed receipt. Failures, partial reads and empty pages stay distinct. | Frontend, receipt-browser, build and four-layout walk. Reviewer requested More, narrower count labels and no arbitrary first field. A field is shortcut only if it is the **sole** pending field on an untruncated page. |
| 3 · Products | Explicit product/revision, one priority action, three prominent coverage measures. Rank only with a complete, nonzero comparable material basis. With a confirmed line, open its comparisons; otherwise open the dedicated private lines directory (not the tracker homepage). No candidate is inferred. All rows, source cells, critical gaps, pricing bases, HS context and original links remain available. Multiple linked certificates can be compared, including restricted ones; conflicts are surfaced before detail. | Frontend, build, receipt-browser, four layouts and real HTTP/Postgres/native-worker value tracker incl. withdrawal. Reviewer found the action below the fold; moved it adjacent to product/revision and changed mobile percentages to labelled rows. The dedicated directory removes the return-to-tracker loop and retains explicit human selection/creation. |
| 4 · Documents & Review | Upload and recent document work precede optional search/indexing tools. Every completed inventory row has separate original-reading and Review links; paginated inventory remains available. UUIDs are disclosed on demand. Review begins with inventory, not manual ID lookup. Cited original, alternatives, decision history, retry and conflict handling remain. Mobile field selection is keyboard-operable; reading the document is not a decision. | Frontend, build, five receipt-browser cases, two locale/consent/search compatibility cases, four layouts. Replaced misleading “Upload & Index” copy. One exact citation can be primary; with multiple citations open the cited page when known, otherwise the original reading, with each individual locator still available. |
| 5 · Independent validation | Compared before/after, exercised the built app and the real local persistence path with invented workbooks, including empty state, role differences, focus/navigation and no-link coverage. | Initial ESLint run caught indentation errors; corrected, then reran lint/build and browser gates. Independent reviewer also identified a task loop: it now has a dedicated regression which fails if the destination advertises reopening the tracker as its main action. See results and limits below. |

**Independent closeout:** after both gate-5 blockers were corrected, the native `ux-specialist` re-read the final tree, test results and mobile captures. Its verdict was **no open P0/P1 for local review**. The principal confirmed the directory destination, equal decisions, explicit evidence boundaries and passing final checks. This is not deployment approval.

## Visual evidence

These are browser screenshots, not design renders. Each synthetic fixture comparison uses the same role and viewport. The additional live captures use different invented data; their percentages are not comparable to the comparison-board fixture.

| Flow | Before implementation | Final desktop · light | Final mobile · dark |
|---|---|---|---|
| Documents | [Before](implementation/p0-0-1440-light.png) | [Inbox](implementation/p5-0-1440-light.png) | [Inbox](implementation/p5-0-390-dark.png) |
| Review | [Before](implementation/p0-2-1440-light.png) | [Source and decisions](implementation/p5-2-1440-light.png) | [Field selector and source](implementation/p5-2-390-dark.png) |
| Tracker | [Before desktop](implementation/p0-3-1440-light.png) · [mobile](implementation/p0-3-390-dark.png) | [Priority and coverage](implementation/p5-3-1440-light.png) | [Priority and coverage](implementation/p5-3-390-dark.png) |
| Workspace | No dedicated overview; [previous Products landing](implementation/p0-1-1440-light.png) | [Work summary](implementation/p5-6-1440-light.png) | [Work summary](implementation/p5-6-390-dark.png) |

**Local-only evidence:** the built-stack and intermediate checkpoint screenshots remain in the review worktree. Only the intercepted synthetic before/after screenshots linked above are included in this PR. To repeat the built-stack journey, use the browser tests below.

## Observed actions and data

- **Products → scoped value tracker:** 3 activations on the live single-revision fixture (open tracker, pick BOM, run). Reopening that same, previously read scope during the same signed-in session takes **1**. A cold multirevision case still requires an explicit revision choice; the audit recorded **4**. Direct result URLs remain reproducible. The shortcut is not a durable server bookmark.
- **Documents → Review for a particular receipt:** one activation directly from its inventory row. Selecting a specific field is a second activation on desktop (previously three: receipt, Review, field). On mobile, opening the compact field chooser is an extra deliberate action. No savings are claimed for verification of a certificate or writing a reason.
- The demo BOM has three native inputs. Its displayed known / regional / unknown shares are **0% / 0% / 100%** before any link. The largest comparable open input is **SYN-RAIL, CAD 60**. A second disposable test verifies that a fully reviewed declaration row still leaves the corresponding input unknown before linking, then verifies changing coverage and withdrawal against the real worker/API. The historical seven-input **68.98%** staging example is not this fixture and was not replayed.
- Screen comprehension in three seconds is **a hypothesis**, not a measured result. At 390 × 844 the bottom of the real primary action was at 430 CSS px (fully visible before scrolling); comprehension and decision quality require first-time users.

## Regression evidence and reproduction

Run commands from the repository root. Browser tests use `SPURS_BROWSER_CHANNEL=chrome`. Database-backed suites create their own loopback-only projects, not the persistent review preview.

| Command / suite | Scope |
|---|---|
| `npm --prefix frontend run lint`, `npm --prefix frontend run build`, `git diff --check` | ESLint, TypeScript/Vite production bundle and patch whitespace. Build warns about an existing large chunk; not a runtime assertion. |
| `node --test frontend/tests/*.test.mjs` | Tracker/address/citation regressions, complete material basis, restricted and active certificates, no speculative candidates. |
| `python -B tests/integration/test_hybrid_ui.py -v` | Real local empty workspace → inventory → Review → tracker → directory → reopen; checks decision parity, 0/0/100, mobile Tab loop, Escape and horizontal bounds. |
| `test_receipt_review_ui.py` (5), `test_workspace_pr24_ui.py` (3), `test_document_original_json_ui.py` (3) | Playwright with intercepted synthetic responses: original/locator focus, human decision and version conflicts, errors, read-only and session boundaries, locale, explicit OCR header vs local and retry invariants. No provider traffic. |
| `test_document_ui.py` (3), `test_workspace_ui.py` (2), `test_product_proof.py` (1), `test_value_tracker.py` (1) | Local integration and browser/API exercises: native reading or test reader, admission/replay, roles, persistent review, linked disagreements, reliance and invalidation; material-value accounting tested separately from the UI. Run each as `python -B tests/integration/<name>.py -v`. |
| `pwsh -NoProfile -File tests/quality/Test-ClassSize.ps1`; `python -B tests/quality/test_public_locales.py`; `node --test tests/quality/test_ui_copy.mjs` | Structural size gate, public locales, catalog-backed UI text. |
| Four-layout checkpoint walkthrough | Existing local audit harness replayed Documents, Products, Review, scoped tracker, sample Buyer access, Settings and (once added) Workspace, at 1440/light, 1280/dark, 390/dark, 320/light. Small screens checked geometry and closed-drawer keyboard exclusion. |
| `tests/integration/hybrid_preview_walk.py` | Read-only replay of the persistent built preview. Arguments: loopback origin, invented BOM receipt UUID, invented declaration receipt UUID and screenshot directory. Refuses non-loopback origins and browser writes. |

**Final gate results:** build, lint, diff, all **10** frontend tests, live Hybrid journey, consent/locale compatibility (**3** cases including generic form submit), receipt Review (**5**), original JSON (**3**), workspace roles (**2**), document intake (**3**), live product proof (**1**), live value tracker (**1**), locale/copy/size checks and final four-layout replay all passed. The persistent preview replay also passed mobile Review keyboard selection and 200% CSS zoom geometry on the four principal routes (not a full browser-zoom accessibility audit). The preview's native worker is for workbooks; do not use it as evidence that local PDF parsing or external OCR is configured here.

### Pre-PR replay on the updated branch

After incorporating `origin/main` (`e8c03b0`), all eight local integration suites listed above passed again (19 cases total), along with all 10 frontend tests, lint, build, copy, locale and class-size checks. The read-only Playwright walkthrough on the built loopback preview passed mobile keyboard selection and 200% CSS zoom geometry. The bundle-size warning remains; no CI, staging, external OCR or user-study result is implied by these checks.

## Limits that matter for approval

- **API boundaries:** there is no global pending-count service, reliable safe filename in inventory, or product-specific list of unlinked eligible certificates. Scope is labelled. Explicit review of type, dates, identity, goods row and the human link/reason remain in place. A reference line alone does not establish eligibility.
- **Private vs sample:** the unauthenticated passport route and Buyer access demo still use example data. A preview, a reviewed source, a link and a field-level reliance choice are different states. No publishing capability was added; a conflict or expired/restricted link cannot be upgraded by styling.
- **Financial/legal scope:** known evidence, regional evidence and unknown material value are parts of a sourcing assessment. They are not regional value content, CUSMA eligibility or a certificate. Missing/mixed costs do not become a zero-valued input.
- **Accessibility:** real-browser keyboard, mobile reflow, both themes, focus return, semantic controls, locale switching and critical failure paths were exercised. These are targeted tests, not a full WCAG 2.2 AA assessment, screen-reader study, every viewport in every locale, or a three-second user test.
- **Environment:** local synthetic native XLSX exercises are not proof of provider availability, deployed PDF reader wiring, environment parity, acceptance by users, or staging/production readiness. No external documents, deployment or merge to main.

**Change surface:** frontend Workspace, shell/navigation, Documents/Review, Products tracker and linked-certificate presentation, three translation catalogs, browser/regression tests, this report and evidence. The pull request is for human review, not authorization to merge or deploy.
