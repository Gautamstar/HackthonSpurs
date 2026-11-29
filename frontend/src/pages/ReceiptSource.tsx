import type { CandidateEvidence, ReviewSource } from "../api/reviews";
import { locationText, readingHref } from "../data/receiptRoutes";
import { t } from "../i18n/messages";

/** Distinguish a layout-derived physical line from raw transcript line numbering. */
export function VisualRow({ source }: { source: ReviewSource }) {
  const row = source.rowContext;
  return row?.geometry ? <p>{t("privateProduct.visualRow", row.page, row.fragmentOrdinal, row.headerLine, row.rowLine)}</p> : null;
}

/** Link one verbatim source coordinate to the private technical reading of the same receipt. */
export function CitationLink({ receipt, evidence, primary }: { receipt: string; evidence: CandidateEvidence; primary?: boolean }) {
  const label = locationText(evidence.locator);
  return <a className={primary ? "btn btn--primary" : undefined} href={readingHref(receipt, evidence.locator)} aria-label={t("receiptReview.openSourceAt", label)}>{primary ? t("receiptReview.openSourceAt", label) : label}</a>;
}

/** Show the system's original assertion and every unchanged citation as plain text. */
export function ReceiptSource({ receipt, source }: { receipt: string; source: ReviewSource }) {
  return <section className="rq__preview" aria-labelledby="receipt-review-source">
    <div className="rq__preview-head"><h2 className="rq__colhead" id="receipt-review-source">{t(`receiptReview.field.${source.field}`)} · {t("receiptReview.source")}</h2></div>
    <div className="receipt-review__body">
      <dl>
        <dt>{t("receiptReview.rawValue")}</dt><dd className="receipt-review__literal">{source.rawValue}</dd>
        <dt>{t("receiptReview.sourceValue")}</dt>
        <dd className="receipt-review__literal">{source.normalizedValue ?? t("receiptReview.noValue")} {source.unit}</dd>
        <dt>{t("receiptReview.candidateState")}</dt><dd>{t(`receiptReview.source.${source.status}`)}</dd>
      </dl>
      <VisualRow source={source} />
      {source.evidence.length > 1 && <a className="btn btn--primary"
        href={readingHref(receipt, source.rowContext ? { kind: "page", page: source.rowContext.page } : undefined)}>
        {t(source.rowContext ? "hybrid.openCitedPage" : "hybrid.inspectReading")}</a>}
      <ol className="receipt-review__citations">
        {source.evidence.map((evidence, index) => <li key={index}>
          <CitationLink receipt={receipt} evidence={evidence} primary={source.evidence.length === 1} />
          {evidence.cellSource === "formulaCache" && <span> · {t("workbook.cache")}</span>}
          <blockquote className="receipt-review__literal">{evidence.excerpt}</blockquote>
        </li>)}
      </ol>
    </div>
  </section>;
}
