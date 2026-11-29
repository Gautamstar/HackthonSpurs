import type { TrackerLine } from "../api/productTracker";
import { productLineHref } from "../api/productLines";
import { receiptHref } from "../data/receiptRoutes";
import { trackerLineLabel } from "../data/trackerPresentation";
import { t } from "../i18n/messages";
import { TrackerCells, TrackerOriginSources } from "./TrackerCitations";
import { TrackerCostRecord } from "./TrackerCoverage";
import { TrackerHsReview } from "./TrackerHsReview";

/** Preserve original amount, citation, presented HS and reviewed proof details for the selected physical input. */
export function TrackerInputDetails({ line, index }: { line: TrackerLine; index: number }) {
  return <div className="private-proof tracker-source-details">
    <h3 tabIndex={-1} id={`tracker-details-heading-${index}`}>{t("tracker.detailsFor", trackerLineLabel(line, index))}</h3>
    <TrackerCells citation={line.source} label="tracker.rowCitation" />
    <dl className="tracker-metrics">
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
    </dl>
    <TrackerOriginSources proofs={line.originProofs} />
    <nav className="receipt-review__links" aria-label={t("tracker.inputLinks")}>
      <a href={receiptHref("review", line.source.documentId)}>{t("tracker.reviewBom")}</a>
      {line.proofLineId && <a href={productLineHref(line.proofLineId)}>{t("tracker.openComparisons")}</a>}
    </nav>
  </div>;
}
