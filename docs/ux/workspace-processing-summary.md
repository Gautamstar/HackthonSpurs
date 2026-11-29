# Workspace processing summary

The private **Workspace** page shows the processing snapshot to both readers and administrators. It issues one authenticated, uncached `GET /api/workspace/automation-summary` on entry and another only when the user activates **Refresh counts**. It does not page through the document inventory or read individual receipts to build these counts.

The server supplies a total and partitions it into reading available, partial reading, processing pending, reading unavailable and unclassified. The UI displays counts only for a complete, internally consistent partition of non-negative, JavaScript-safe integers. A valid all-zero snapshot is shown as empty. An unavailable response is kept distinct from zero and offers a retry. The counts describe technical reading, not human reviews, approvals, regulatory determinations or money. The status totals are not filter links: **Open documents** opens the existing general inventory. The human review queue, product evidence and the available saved-work shortcut remain separate.

Administrators can explicitly expand **First-page analysis** to run the legacy automated diagnostics. Only the first inventory page is scanned by this panel; findings, recovery leads and passport signals there are neither workspace-wide totals nor human decisions. No browser-derived currency sum is shown in Workspace. The separate investigation pages are unchanged.

## Frontend checks

With Playwright and Chrome installed, run from the product root:

```powershell
npm --prefix frontend run lint
npm --prefix frontend run build
node --test frontend/tests/locale-catalogs.test.mjs
$env:SPURS_BROWSER_CHANNEL = 'chrome'
$env:PYTHONUTF8 = '1'
python -B tests/integration/test_workspace_automation_ui.py -v
```

The browser test serves only synthetic responses to the compiled bundle. Set `SPURS_AUTOMATION_CAPTURE=.local/demo-kpi-visual` in the shell to save local screenshots. The browser test does not verify the running API or its database aggregate.
