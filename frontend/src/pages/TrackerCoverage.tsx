import type { TrackerCost, TrackerResult } from "../api/productTracker";
import { trackerAmount } from "../data/trackerPresentation";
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
  return complete && percent !== null
    ? new Intl.NumberFormat(getLanguage(), { style: "percent", maximumFractionDigits: 2 }).format(percent / 100)
    : t("tracker.notCalculable");
}

/** Keep known subtotals, complete BOM denominator and independent finished-unit costing distinct. */
export function TrackerCoverage({ result }: { result: TrackerResult }) {
  const { currency, denominatorComplete, costedLineCount, missingCostLineCount } = result;
  const amounts: [MessageKey, number | null][] = [
    ["tracker.denominator", denominatorComplete ? result.totalValue : null],
    ["tracker.knownValue", result.knownValue],
    ["tracker.regionalValue", result.regionalValue],
    ["tracker.nonRegionalValue", result.nonRegionalValue],
    ["tracker.unknownOriginValue", result.unknownOriginValue],
  ];
  return <section className="panel private-proof" aria-labelledby="tracker-coverage">
    <h2 id="tracker-coverage">{t("tracker.coverage")}</h2>
    <p>{t("tracker.coverageDefinition")}</p>
    <dl className="tracker-metrics">
      <div><dt>{t("tracker.evidenceCoverage")}</dt>
        <dd>{coveragePercent(denominatorComplete, result.evidenceCoveragePercent)}</dd></div>
      <div><dt>{t("tracker.regionalEvidenceCoverage")}</dt>
        <dd>{coveragePercent(denominatorComplete, result.regionalEvidencePercent)}</dd></div>
      {amounts.map(([label, amount]) => <div key={label}>
        <dt>{t(label)}</dt><dd>{trackerAmount(amount, currency)}</dd>
      </div>)}
    </dl>
    <p>{t("tracker.costCount", costedLineCount, missingCostLineCount)}</p>
    {!denominatorComplete && <p role="status">{t("tracker.incompleteDenominator")}</p>}
    <p className="notice">{t("tracker.notRvc")}</p>
    <h3>{t("tracker.finishedUnitCost")}</h3>
    <p>{t(`tracker.compatibility.${result.costCompatibility}`)}</p>
    {result.costingReceiptId && <TrackerCostRecord cost={result.finishedUnitCost} label="tracker.costingCitation" />}
  </section>;
}
