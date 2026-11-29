import type { TrackerLine, TrackerResult } from "../api/productTracker";
import { productLineHref } from "../api/productLines";
import { receiptHref } from "../data/receiptRoutes";
import { highestComparableGap, rankTrackerGaps, trackerAmount, trackerLineLabel } from "../data/trackerPresentation";
import { getLanguage } from "../i18n/locale";
import { t, type MessageKey } from "../i18n/messages";
import { TrackerCells, TrackerOriginSources } from "./TrackerCitations";
import { TrackerCostRecord } from "./TrackerCoverage";
import { TrackerHsReview } from "./TrackerHsReview";

const originActions: Record<string, MessageKey> = {
  origin_unlinked: "tracker.gap.originUnlinked",
  origin_conflict: "tracker.gap.originConflict",
  origin_unresolved: "tracker.gap.originUnresolved",
  source_expired: "tracker.gap.originExpired",
  source_not_current: "tracker.gap.originNotCurrent",
  origin_type_unconfirmed: "tracker.gap.originType",
  origin_validity_unconfirmed: "tracker.gap.originValidity",
  source_scope_conflict: "tracker.gap.originScope",
  metadata_conflict: "tracker.gap.originConflict",
};
const resultActions: Record<string, MessageKey> = {
  bom_scope_unconfirmed: "tracker.gap.bomScope",
  bom_inputs_incomplete: "tracker.gap.bomInputs",
  bom_input_cost_unavailable: "tracker.gap.bomCosts",
  material_currency_mismatch: "tracker.gap.currency",
  material_zero_denominator: "tracker.gap.zero",
  material_value_out_of_bounds: "tracker.gap.bomCosts",
  costing_unavailable: "tracker.compatibility.unavailable",
  costing_revision_unconfirmed: "tracker.compatibility.revision_unconfirmed",
  costing_revision_mismatch: "tracker.compatibility.revision_mismatch",
};

/** Focus the input's full record without changing the hash that reopens the tracker. */
function focusInput(index: number) {
  const heading = document.getElementById(`tracker-input-${index}`);
  heading?.focus({ preventScroll: true });
  heading?.scrollIntoView({ block: "start" });
}

/** Point to a real product line or the private line picker, never a guessed certificate. */
export function TrackerPriority({ result }: { result: TrackerResult }) {
  const highest = highestComparableGap(result);
  const priority = highest && result.lines[highest.index];
  if (!priority || !highest) return null;
  return <div className="tracker-priority">
    <h3>{t("hybrid.highest")}: {trackerLineLabel(priority, highest.index)}</h3>
    <p>{trackerAmount(highest.value, result.currency)} · {t(originActions[priority.originIssue ?? ""] ?? "tracker.gap.originUnknown")}</p>
    {priority.proofLineId ? <a className="btn btn--primary" href={productLineHref(priority.proofLineId)}>{t("tracker.openComparisons")}</a>
      : <a className="btn btn--primary" href="#/products/lines">{t("privateProduct.title")}</a>}
  </div>;
}

/** Summarize blocking source gaps first, then rank row actions without comparing mixed currencies. */
export function TrackerGaps({ result }: { result: TrackerResult }) {
  const highest = highestComparableGap(result);
  const gaps = rankTrackerGaps(result);
  if (!highest) gaps.sort((a, b) => a.index - b.index);
  const remaining = gaps.filter(gap => gap.index !== highest?.index);
  const actions = [...new Set(result.issues.map((issue) => resultActions[issue] ?? "tracker.gap.generic"))];
  return <section className="panel private-proof" aria-labelledby="tracker-gaps">
    <h2 id="tracker-gaps">{t("tracker.gaps")}</h2>
    {actions.length > 0 && <ul className="tracker-actions">{actions.map((action) => <li key={action}>{t(action)}</li>)}</ul>}
    {remaining.length > 0 && <>
      <p>{t(highest ? "tracker.gapOrder" : "hybrid.noRank")}</p>
      <ol className="tracker-actions">{remaining.map(({ index, costMissing, originMissing }) => {
        const line = result.lines[index];
        return <li key={index}>
          <button className="btn btn--sm" type="button" onClick={() => focusInput(index)}>
            {trackerLineLabel(line, index)}
          </button>
          <span>{costMissing ? t("tracker.gap.lineCost") : t(originActions[line.originIssue ?? ""] ?? "tracker.gap.originUnknown")}
            {costMissing && originMissing && ` · ${t("tracker.origin.unknown")}`}</span>
        </li>;
      })}</ol>
    </>}
    {gaps.length === 0 && actions.length === 0 && <p>{t("tracker.noGaps")}</p>}
  </section>;
}

/** Show reported quantity and unit without inventing either when the BOM leaves it unknown. */
function quantityText(quantity: number | null, unit: string | null) {
  const number = quantity === null ? t("tracker.unknown") :
    new Intl.NumberFormat(getLanguage(), { maximumFractionDigits: 8 }).format(quantity);
  return `${number} · ${unit ?? t("tracker.unitUnknown")}`;
}

/** Render the exact input, cost bases, reviewed origin and links to existing private actions. */
function InputRecord({ line, index }: { line: TrackerLine; index: number }) {
  const supplier = [line.supplier, line.supplierId].filter(Boolean).join(" · ");
  return <li className="panel private-proof">
    <h3 id={`tracker-input-${index}`} tabIndex={-1}>{trackerLineLabel(line, index)}</h3>
    {line.description && <p>{line.description}</p>}
    <p>{t("tracker.origin." + line.originStatus as MessageKey)} · {line.extendedCost ? trackerAmount(line.extendedCost.amount, line.extendedCost.currency) : t("tracker.unknown")}</p>
    <details><summary>{t("hybrid.inputDetails")}</summary>
      <dl className="tracker-metrics">
        <div><dt>{t("tracker.supplier")}</dt><dd>{supplier || t("tracker.unknown")}</dd></div>
        <div><dt>{t("tracker.quantity")}</dt><dd>{quantityText(line.quantity, line.unit)}</dd></div>
        <div><dt>{t("tracker.lot")}</dt><dd>{line.lotId ?? t("tracker.unknown")}</dd></div>
        <div><dt>{t("tracker.country")}</dt><dd>{line.originCountry ?? t("tracker.unknown")}
          <small className={`tracker-origin tracker-origin--${line.originStatus}`}>{t(`tracker.origin.${line.originStatus}`)}</small>
        </dd></div>
        <div><dt>{t("tracker.unitCost")}</dt><dd><TrackerCostRecord cost={line.unitCost} label="tracker.costCitation" /></dd></div>
        <div><dt>{t("tracker.extendedCost")}</dt><dd><TrackerCostRecord cost={line.extendedCost} label="tracker.costCitation" /></dd></div>
        <div><dt>{t("tracker.documentaryHs")}</dt><dd>
          {line.suggestedHs ? <>
            <span className="receipt-review__literal">{line.suggestedHs.value}</span>
            <small>{t("tracker.documentaryHsCaveat")}</small>
            <TrackerCells citation={line.suggestedHs.source} label="tracker.documentaryHsCitation" />
            <TrackerHsReview citation={line.suggestedHs.source} />
          </> : t("tracker.unknown")}
        </dd></div>
      </dl></details>
    <TrackerCells citation={line.source} label="tracker.rowCitation" />
    <TrackerOriginSources proofs={line.originProofs} />
    {line.originStatus === "unknown" &&
      <p>{t(originActions[line.originIssue ?? ""] ?? "tracker.gap.originUnknown")}</p>}
    <nav className="receipt-review__links" aria-label={t("tracker.inputLinks")}>
      <a href={receiptHref("review", line.source.documentId)}>{t("tracker.reviewBom")}</a>
      {line.proofLineId
        ? <a href={productLineHref(line.proofLineId)}>{t("tracker.openComparisons")}</a>
        : <a href="#/products">{t("tracker.openPrivateProducts")}</a>}
    </nav>
  </li>;
}

/** Keep every input in the selected BOM's order, including inputs with missing costs or evidence. */
export function TrackerInputs({ lines }: { lines: TrackerLine[] }) {
  return <section className="private-proof" aria-labelledby="tracker-inputs">
    <h2 id="tracker-inputs">{t("tracker.inputs", lines.length)}</h2>
    {lines.length > 0 ? <ol className="private-proof__list">{lines.map((line, index) =>
      <InputRecord key={index} line={line} index={index} />)}</ol> : <p>{t("tracker.noInputs")}</p>}
  </section>;
}
