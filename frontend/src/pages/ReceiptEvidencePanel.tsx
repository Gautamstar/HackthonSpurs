import { describeProblem } from "../api/client";
import type { ReviewSummary } from "../api/reviews";
import { isReceiptId, readingHref, receiptHref } from "../data/receiptRoutes";
import { isCost, reviewedValue } from "../data/reviews";
import { useReceiptEvidence } from "../data/useReceiptEvidence";
import { t } from "../i18n/messages";
import { ReceiptEvidenceRows } from "./ReceiptEvidenceRows";
import { ReceiptPicker } from "./ReceiptPicker";
import "./ReceiptReview.css";

/** Group items by the key supplied by the caller without converting units or numerical strings. */
function groupBy<T, K>(items: T[], getKey: (item: T) => K) {
  const groups = new Map<K, T[]>();
  for (const item of items) {
    const key = getKey(item);
    const group = groups.get(key) ?? [];
    group.push(item);
    groups.set(key, group);
  }
  return groups;
}

/** Show counts of reviewed assertions by cost basis and each confirmed currency, never an aggregate amount or legal metric. */
function CostCoverage({ items }: { items: ReviewSummary[] }) {
  const costs = items.filter((item) => isCost(item.source.field));
  const byBasis = groupBy(costs, (item) => item.source.field);
  return <div>
    <h3>{t("receiptReview.costCoverage")}</h3>
    <p>{t("receiptReview.coverageBasis")}</p>
    {costs.length ? <ul>{[...byBasis].map(([field, assertions]) => {
      const values = assertions.flatMap((item) => reviewedValue(item) ?? []);
      const byUnit = groupBy(values, (value) => value.unit);
      return <li key={field} data-cost-basis={field}>
        {t("receiptReview.coverageCount", t(`receiptReview.field.${field}`), values.length, assertions.length)}
        {values.length > 0 && <ul>{[...byUnit].map(([unit, reviewed]) =>
          <li key={unit}>{t("receiptReview.coverageUnit", reviewed.length, unit ?? "")}</li>,
        )}</ul>}
      </li>;
    })}</ul> : <p>{t("receiptReview.noCostBasis")}</p>}
  </div>;
}

/** Add one receipt's evidence or gaps to the existing Products/Problems screen without altering the synthetic product. */
export function ReceiptEvidencePanel({ receipt, screen }: { receipt: string; screen: "products" | "problems" }) {
  return <section className="panel receipt-review__tracker" aria-labelledby="receipt-review-tracker">
    <h2 id="receipt-review-tracker">{t(screen === "products" ? "receiptReview.tracker" : "receiptReview.gaps")}</h2>
    <p>{t("receiptReview.trackerIntro")}</p>
    {isReceiptId(receipt) ? <LoadedReceiptEvidence key={receipt} receipt={receipt} screen={screen} /> : <>
      {receipt && <p role="alert">{t("documents.invalidDocumentLink")}</p>}
      <ReceiptPicker screen={screen} />
    </>}
  </section>;
}

/** Read the selected receipt afresh and present confirmed review heads or explicit failures. */
function LoadedReceiptEvidence({ receipt, screen }: { receipt: string; screen: "products" | "problems" }) {
  const { state, reload } = useReceiptEvidence(receipt);
  const gapsOnly = screen === "problems";
  return <>
    <nav className="receipt-review__links" aria-label={t("receiptReview.receiptLinks")}>
      <a href={receiptHref("review", receipt)}>{t("receiptReview.openReview")}</a>
      <a href={readingHref(receipt)}>{t("intake.openReceipt")}</a>
      <a href={receiptHref(gapsOnly ? "products" : "problems", receipt)}>
        {t(gapsOnly ? "receiptReview.openTracker" : "receiptReview.openProblems")}
      </a>
      <a href={gapsOnly ? "#/problems/reviewed" : "#/products"}>{t("receiptReview.anotherReceipt")}</a>
    </nav>
    <p className="mono receipt-review__receipt">{receipt}</p>
    {state.kind === "loading" && <p role="status">{t("receiptReview.loading")}</p>}
    {state.kind === "error" && <p role="alert">{describeProblem(state.code)}</p>}
    {state.kind !== "loading" && <button type="button" className="btn btn--sm" onClick={reload}>{t("receiptReview.reloadList")}</button>}
    {state.kind === "ready" && <>
      {!state.items.length && <p>{t("receiptReview.empty")}</p>}
      {!gapsOnly && <CostCoverage items={state.items} />}
      {gapsOnly && state.items.length > 0 && <p>{t("receiptReview.gapsIntro")}</p>}
      <ReceiptEvidenceRows groups={state.groups} receipt={receipt} gapsOnly={gapsOnly} />
    </>}
  </>;
}
