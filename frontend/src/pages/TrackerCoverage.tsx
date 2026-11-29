import type { TrackerCost, TrackerResult } from "../api/productTracker";
import { isReceiptId } from "../data/receiptRoutes";
import { hasCoverageDenominator, trackerAmount, trackerDate } from "../data/trackerPresentation";
import { getLanguage } from "../i18n/locale";
import { t, type MessageKey } from "../i18n/messages";
import { TrackerCells } from "./TrackerCitations";

/** Display a cost alongside both its semantic basis and native source. */
export function TrackerCostRecord({ cost, label }: { cost: TrackerCost | null; label: MessageKey }) {
  return <div className="tracker-cost">
    <div>{cost ? trackerAmount(cost.amount, cost.currency) : t("tracker.unknown")}</div>
    {cost && <>
      <small>{t(`tracker.basis.${cost.basis}`)}</small>
      <TrackerCells citation={cost.source} label={label} />
    </>}
  </div>;
}

/** Render a server percentage only when the denominator is complete and the ratio is available. */
function coveragePercent(complete: boolean, percent: number | null) {
  return complete && percent !== null && Number.isFinite(percent) && percent >= 0 && percent <= 100
    ? new Intl.NumberFormat(getLanguage(), { style: "percent", maximumFractionDigits: 2 }).format(percent / 100)
    : t("tracker.notCalculable");
}

/** Present the independent evaluation and cost dates; the latter needs an actual native cite. */
function TrackerDates({ result }: { result: TrackerResult }) {
  const evaluated = trackerDate(result.asOf);
  const dated = result.costBasisDate;
  const source = dated?.source;
  const printed = source && isReceiptId(source.documentId) &&
    source.documentId.toLowerCase() === result.bomReceiptId.toLowerCase() &&
    typeof source.sheet === "string" && source.sheet.length > 0 && source.sheet.length <= 31 &&
    Array.isArray(source.cells) && source.cells.length > 0 &&
    source.cells.every(cell => /^[A-Z]{1,3}[1-9][0-9]{0,6}$/.test(cell)) && trackerDate(dated?.date);
  return <dl className="tracker-dates">
    <div><dt>{t("tracker.evaluatedOn")}</dt><dd>
      {evaluated ? <time dateTime={result.asOf!}>{evaluated}</time> : t("tracker.evaluationUnknown")}
    </dd></div>
    <div><dt>{t("tracker.costBasisDate")}</dt><dd>
      {printed && source ? <>
        <time dateTime={dated!.date}>{printed}</time>
        <TrackerCells citation={source} label="tracker.costDateCitation" />
      </> : t("tracker.basisDateUnknown")}
    </dd></div>
  </dl>;
}

/** Keep known subtotals, complete BOM denominator and independent finished-unit costing distinct. */
export function TrackerCoverage({ result }: { result: TrackerResult }) {
  const { currency, denominatorComplete, costedLineCount, missingCostLineCount } = result;
  const hasBasis = hasCoverageDenominator(result);
  const amounts: [MessageKey, number | null][] = [
    ["tracker.denominator", denominatorComplete ? result.totalValue : null],
    ["tracker.knownValue", result.knownValue],
    ["tracker.regionalValue", result.regionalValue],
    ["tracker.nonRegionalValue", result.nonRegionalValue],
    ["tracker.unknownOriginValue", result.unknownOriginValue],
  ];
  return <section className="panel private-proof" aria-labelledby="tracker-coverage">
    <h2 id="tracker-coverage">{t("tracker.coverage")}</h2>
    <p className="tracker-denominator">{t("tracker.materialDenominator")}: <strong>{trackerAmount(denominatorComplete ? result.totalValue : null, currency)}</strong></p>
    <dl className="tracker-metrics tracker-metrics--headline">
      <div><dt>{t("tracker.evidenceCoverage")}</dt>
        <dd>{coveragePercent(hasBasis, result.evidenceCoveragePercent)}</dd></div>
      <div><dt>{t("tracker.regionalEvidenceCoverage")}</dt>
        <dd>{coveragePercent(hasBasis, result.regionalEvidencePercent)}</dd>
        <dd className="tracker-metrics__note">{t("tracker.regionalSubset")}</dd></div>
      <div><dt>{t("hybrid.unknownCoverage")}</dt>
        <dd>{coveragePercent(hasBasis, result.totalValue !== null && result.totalValue > 0 && result.unknownOriginValue !== null
          ? result.unknownOriginValue / result.totalValue * 100 : null)}</dd></div>
    </dl>
    <TrackerDates result={result} />
    <p>{t("tracker.knownValue")}: <strong>{trackerAmount(result.knownValue, currency)}</strong>. {t("tracker.knownCostBoundary")}</p>
    <p className="tracker-caveat">{t("tracker.notRvc")}</p>
    {!denominatorComplete && <p role="status">{t("tracker.incompleteDenominator")}</p>}
    {denominatorComplete && result.totalValue === 0 && <p role="status">{t("tracker.gap.zero")}</p>}
    {result.costCompatibility === "revision_mismatch" && <p role="status">{t("tracker.compatibility.revision_mismatch")}</p>}
    <details><summary>{t("hybrid.costBasis")}</summary>
      <p>{t("tracker.coverageDefinition")}</p>
      <dl className="tracker-metrics">
        {amounts.map(([label, amount]) => <div key={label}>
          <dt>{t(label)}</dt><dd>{trackerAmount(amount, currency)}</dd>
        </div>)}
      </dl>
      <p>{t("tracker.costCount", costedLineCount, missingCostLineCount)}</p>
      <h3>{t("tracker.finishedUnitCost")}</h3>
      <p>{t(`tracker.compatibility.${result.costCompatibility}`)}</p>
      {result.costingReceiptId && <TrackerCostRecord cost={result.finishedUnitCost} label="tracker.costingCitation" />}
    </details>
  </section>;
}
