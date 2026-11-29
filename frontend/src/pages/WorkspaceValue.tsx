import { useCallback, useState } from "react";
import type { DirectoryPage } from "../api/evidenceDirectory";
import { getTracker, type TrackerResult } from "../api/productTracker";
import { dashboardChoices } from "../data/dashboardEvidence";
import { ficheHref, isReceiptId } from "../data/receiptRoutes";
import { trackerHref, type TrackerSelection } from "../data/trackerAddress";
import { trackerAmount, trackerDate } from "../data/trackerPresentation";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { getLanguage } from "../i18n/locale";
import { t } from "../i18n/messages";
import { TrackerCells } from "./TrackerCitations";
import { directoryLocation } from "./directory/presentation";

const bucketLabels = ["tracker.regionalValue", "tracker.nonRegionalValue", "tracker.unknownOriginValue"] as const;
const bucketKinds = ["regional", "non-regional", "unknown"] as const;

/** Validate an exact response pinned to its source receipt, product and revision before showing its amounts. */
function matchesSelection(value: TrackerResult, selection: TrackerSelection) {
  const costId = (id: unknown) => typeof id === "string" ? id.toLowerCase() : "";
  return !!value && value.productKey === selection.productKey && value.revision === selection.revision &&
    costId(value.bomReceiptId) === costId(selection.bomReceiptId) &&
    costId(value.costingReceiptId) === costId(selection.costingReceiptId) && Array.isArray(value.lines);
}

/** Use the server's complete, comparable partition for the chart; missing and unknown are not interchangeable. */
function completeBuckets(result: TrackerResult) {
  const amounts = [result.regionalValue, result.nonRegionalValue, result.unknownOriginValue];
  const total = result.totalValue;
  if (result.denominatorComplete !== true || !/^[A-Z]{3}$/.test(result.currency ?? "") ||
    total === null || !Number.isFinite(total) || total < 0 ||
    !amounts.every((value): value is number => value !== null && Number.isFinite(value) && value >= 0)) return;
  const sum = amounts.reduce((overall, value) => overall + value, 0);
  if (!Number.isFinite(sum) || (total === 0 ? sum !== 0 : Math.abs(sum - total) / total > 1e-10)) return;
  return { total, amounts };
}

/** Clearly distinguish an evaluation date from a cost date actually printed in the selected native BOM. */
function ScopeDates({ result }: { result: TrackerResult }) {
  const asOf = trackerDate(result.asOf);
  const native = result.costBasisDate;
  const source = native?.source;
  const printed = source && isReceiptId(source.documentId) &&
    source.documentId.toLowerCase() === result.bomReceiptId.toLowerCase() &&
    typeof source.sheet === "string" && source.sheet.length > 0 && source.sheet.length <= 31 &&
    Array.isArray(source.cells) && source.cells.length > 0 &&
    source.cells.every(cell => /^[A-Z]{1,3}[1-9][0-9]{0,6}$/.test(cell)) && trackerDate(native?.date);
  return <dl className="workspace-value__dates">
    <div><dt>{t("tracker.evaluatedOn")}</dt>
      <dd>{asOf ? <time dateTime={result.asOf!}>{asOf}</time> : t("tracker.evaluationUnknown")}</dd></div>
    <div><dt>{t("tracker.costBasisDate")}</dt>
      <dd>{printed && native && source ? <><time dateTime={native.date}>{printed}</time>
        <TrackerCells citation={source} label="tracker.costDateCitation" /></> : t("tracker.basisDateUnknown")}</dd></div>
  </dl>;
}

/** Present the compact value and provenance summary for one exact tracker result. */
function ScopeValue({ result }: { result: TrackerResult }) {
  const complete = completeBuckets(result);
  const percent = result.evidenceCoveragePercent;
  const coverage = complete && complete.total > 0 && percent !== null && Number.isFinite(percent) &&
    percent >= 0 && percent <= 100
    ? new Intl.NumberFormat(getLanguage(), { style: "percent", maximumFractionDigits: 2 }).format(percent / 100)
    : t("tracker.notCalculable");
  return <>
    <p>{t("tracker.basis.material_per_finished_unit")}</p>
    <dl className="workspace-evidence__indicators workspace-value__head">
      <div><dt>{t("tracker.materialDenominator")}</dt>
        <dd>{trackerAmount(complete?.total ?? null, result.currency)}</dd></div>
      <div><dt>{t("tracker.evidenceCoverage")}</dt><dd>{coverage}</dd></div>
    </dl>
    {complete && complete.total > 0 && <div className="workspace-value__bar" aria-hidden="true">
      {complete.amounts.map((amount, index) => amount > 0 &&
        <span key={bucketKinds[index]} data-origin={bucketKinds[index]} style={{ flexGrow: amount / complete.total }} />)}
    </div>}
    <dl className="workspace-evidence__indicators workspace-value__buckets">
      {bucketLabels.map((label, index) => <div key={label} data-origin={bucketKinds[index]}>
        <dt>{t(label)}</dt><dd>{trackerAmount(complete?.amounts[index] ?? null, result.currency)}</dd>
      </div>)}
    </dl>
    <ScopeDates result={result} />
    {!complete && <p role="status">{t("tracker.incompleteDenominator")}</p>}
    {complete?.total === 0 && <p role="status">{t("tracker.gap.zero")}</p>}
    <p>{t("tracker.notRvc")}</p>
  </>;
}

/** Read the exact BOM receipt, product, revision and optional costing parameters without guessing another scope. */
function ActiveValue({ selection }: { selection: TrackerSelection }) {
  const { bomReceiptId, costingReceiptId, productKey, revision } = selection;
  const read = useCallback((signal: AbortSignal) => getTracker({ bomReceiptId, costingReceiptId, productKey, revision }, signal),
    [bomReceiptId, costingReceiptId, productKey, revision]);
  const { state, reload } = usePrivateQuery(read);
  return <>
    <p className="workspace-value__selection"><strong>{productKey} · {t("hybrid.revision", revision)}</strong>
      {" · "}<a href={ficheHref(bomReceiptId)}>{t("demoCosts.openBomSource")}</a></p>
    {state.kind === "loading" && <p role="status">{t("tracker.loading")}</p>}
    {state.kind === "error" && <div>
      <p role="alert">{t("demoCosts.valueUnavailable")}</p>
      <button type="button" className="btn" onClick={reload}>{t("directory.retry")}</button>
    </div>}
    {state.kind === "ready" && (matchesSelection(state.data, selection)
      ? <ScopeValue result={state.data} /> : <p role="alert">{t("tracker.scopeMismatch")}</p>)}
  </>;
}

/** Reuse a prior exact selection, open a sole visible BOM only when the catalog is complete, or ask for a choice. */
export function WorkspaceValue({ products, lastScope }: { products?: DirectoryPage; lastScope?: TrackerSelection }) {
  const [picked, setPicked] = useState<string>();
  const choices = products ? dashboardChoices(products.items) : [];
  const alone = products && !products.nextCursor && products.items.length === 1 && choices[0];
  const chosen = choices.find(item => item.entry.id === picked);
  const active = chosen?.selection ?? (!picked ? lastScope ?? (alone ? alone.selection : undefined) : undefined);
  return <section className="panel private-proof workspace-value" aria-labelledby="workspace-value-title">
    <header><h2 id="workspace-value-title">{t("demoCosts.valueTitle")}</h2>
      <p>{t("demoCosts.valueScope")}</p></header>
    {choices.length > 0 && (!alone || lastScope) && <label className="workspace-value__picker">
      <span>{t("demoCosts.chooseBom")}</span>
      <select value={picked ?? ""} onChange={event => setPicked(event.target.value || undefined)}>
        <option value="">{t("demoCosts.pickPrompt")}</option>
        {choices.map(({ entry, selection }, index) => <option key={entry.id} value={entry.id}>
          {selection.productKey} · {t("hybrid.revision", selection.revision)} · {t("demoCosts.visibleSource", index + 1)}
          {entry.locator ? " · " + directoryLocation(entry.locator) : ""}
          {trackerDate(entry.createdAt.slice(0, 10)) ? " · " + trackerDate(entry.createdAt.slice(0, 10)) : ""}
        </option>)}
      </select>
    </label>}
    {active ? <ActiveValue selection={active} /> : <p>{t("demoCosts.chooseHelp")}</p>}
    <a className="btn" href={trackerHref(active)}>{t("tracker.open")}</a>
  </section>;
}
