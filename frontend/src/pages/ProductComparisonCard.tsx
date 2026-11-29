import { useEffect, useId, useRef, useState } from "react";
import { ApiError, describeProblem } from "../api/client";
import { getProductHistory } from "../api/productLines";
import type { CandidateEvidence } from "../api/reviews";
import type { ProductComparison, ProductDetail, ProductEvidenceClaim, RelianceDecision } from "../api/productLines";
import { receiptHref } from "../data/receiptRoutes";
import { t } from "../i18n/messages";
import { CitationLink, VisualRow } from "./ReceiptSource";
import { ProductRelianceForm } from "./ProductRelianceForm";

/** Show source excerpts with original coordinates without interpreting source content as markup. */
function Citations({ receipt, items }: { receipt: string; items: CandidateEvidence[] }) {
  return <ul className="receipt-review__citations">
    {items.map((evidence, index) => <li key={index}>
      <CitationLink receipt={receipt} evidence={evidence} />
      {evidence.cellSource === "formulaCache" && <> · {t("workbook.cache")}</>}
      <blockquote className="receipt-review__literal">{evidence.excerpt}</blockquote>
    </li>)}
  </ul>;
}

/** Show a reviewed claim and its original citations, marking it if selected in a historical decision. */
function Claim({ claim, historical = false, selected = false }: {
  claim: ProductEvidenceClaim; historical?: boolean; selected?: boolean;
}) {
  return <li data-product-claim-id={claim.assertionId}>
    <p className="receipt-review__literal"><strong>{claim.value} {claim.unit}</strong> ·
      {" "}<a href={receiptHref("review", claim.documentId, claim.assertionId)}>
        {t(selected ? "privateProduct.openReliedOnAssertion" : "privateProduct.openAssertion", claim.version)}
      </a>
    </p>
    <p><small>{t("receiptReview.actor", claim.actorId)} · <time dateTime={claim.decidedAt}>{claim.decidedAt}</time></small></p>
    {claim.restriction && <p>{t(`privateProduct.restriction.${claim.restriction}`)}</p>}
    {historical && !!claim.certificate?.reviewedProofs.length && <details>
      <summary>{t("privateProduct.certificateSnapshot")}</summary>
      <ul>{claim.certificate.reviewedProofs.map((proof) => <li key={proof.assertionId}>
        {t(`receiptReview.field.${proof.field}`)} · {proof.value} · {t("privateProduct.version", proof.version)}
        {proof.source && <Citations receipt={claim.documentId} items={proof.source.evidence} />}
      </li>)}</ul>
    </details>}
    <VisualRow source={claim.source} />
    <Citations receipt={claim.documentId} items={claim.source.evidence} />
  </li>;
}

/** Show the decision's recorded action, reason, version and author without rewriting history. */
function Decision({ item }: { item: RelianceDecision }) {
  return <>
    <strong>{t(`privateProduct.action.${item.action}`)}</strong> · {t("privateProduct.version", item.version)}
    <p className="receipt-review__literal">{item.reason}</p>
    <small>{t("receiptReview.actor", item.actorId)} · <time dateTime={item.decidedAt}>{item.decidedAt}</time></small>
  </>;
}

/** Show recent decisions and explicitly page back through older immutable events. */
function RelianceHistory({ id, comparison }: { id: string; comparison: ProductComparison }) {
  const [older, setOlder] = useState<RelianceDecision[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();
  const pending = useRef<AbortController>(null);
  useEffect(() => () => pending.current?.abort(), []);
  const history = [...comparison.history, ...older].sort((a, b) => b.version - a.version);
  const before = history[history.length - 1]?.version ?? 1;
  const limit = Math.min(10, before - 1);

  /** Request the immediately preceding page, preserving the current comparison on a read failure. */
  async function loadEarlier() {
    if (pending.current || !limit) return;
    const controller = new AbortController();
    pending.current = controller;
    setBusy(true);
    setError(undefined);
    try {
      const items = await getProductHistory(id, comparison.field, before - 1 - limit, limit, controller.signal);
      if (!controller.signal.aborted) setOlder((previous) => [...previous, ...items]);
    } catch (err) {
      if (!controller.signal.aborted) setError(err instanceof ApiError ? err.problem.code : "unknown_error");
    } finally {
      if (!controller.signal.aborted) setBusy(false);
      pending.current = null;
    }
  }

  return <details className="receipt-review__history">
    <summary>{t("privateProduct.history")}</summary>
    <ol>{history.map((item) => <li key={item.version}>
      <Decision item={item} />
      {item.comparedBaseline && <p>{t("privateProduct.baselineValue")}: {item.comparedBaseline.value} {item.comparedBaseline.unit}</p>}
      {(item.comparedSources?.length ?? 0) > 0 && <ol>{item.comparedSources?.map((claim) =>
        <Claim key={claim.linkId + ":" + claim.assertionId} historical claim={claim}
          selected={item.action === "rely_on_source" && item.assertionId === claim.assertionId} />)}</ol>}
    </li>)}</ol>
    {busy && <p role="status">{t("privateProduct.loading")}</p>}
    {error && <p role="alert">{describeProblem(error)}</p>}
    {limit > 0 && <button className="btn" type="button" disabled={busy} onClick={() => void loadEarlier()}>
      {t("privateProduct.loadEarlier")}
    </button>}
  </details>;
}

/** Show baseline and linked statements side by side, current reliance, and prior revisions. */
export function ProductComparisonCard({ detail, comparison, canManage, reload }: {
  detail: ProductDetail; comparison: ProductComparison; canManage: boolean; reload: () => void;
}) {
  const label = useId();
  const chosen = comparison.decision && comparison.sources.find((claim) => claim.assertionId === comparison.decision?.assertionId);
  return <section className="panel private-proof" aria-labelledby={label} data-product-field={comparison.field}>
    <h3 id={label}>{t(`receiptReview.field.${comparison.field}`)}</h3>
    <p><strong>{t(`privateProduct.status.${comparison.status}`)}</strong></p>
    <div className="private-proof__compare">
      <div>
        <h4>{t("privateProduct.baselineValue")}</h4>
        <p className="receipt-review__literal">{comparison.baseline
          ? <>{comparison.baseline.value} {comparison.baseline.unit}</>
          : t("receiptReview.noValue")}</p>
        {comparison.baselineRestriction && <p>{t(`privateProduct.restriction.${comparison.baselineRestriction}`)}</p>}
        {detail.line.source && comparison.baseline?.source && <Citations receipt={detail.line.source.documentId}
          items={comparison.baseline.source.evidence} />}
      </div>
      <div>
        <h4>{t("privateProduct.linkedValues")}</h4>
        {comparison.sources.length ? <ol className="private-proof__list">{comparison.sources.map((claim) =>
          <Claim key={claim.linkId + ":" + claim.assertionId} claim={claim} />)}</ol> : <p>{t("receiptReview.noValue")}</p>}
      </div>
    </div>
    <h4>{t("privateProduct.currentReliance")}</h4>
    {comparison.decision ? <div data-reliance-version={comparison.decision.version}>
      <Decision item={comparison.decision} />
      {chosen && <p><a href={receiptHref("review", chosen.documentId, chosen.assertionId)}>
        {t("privateProduct.openAssertion", chosen.version)}
      </a></p>}
    </div> : <p>{t(comparison.history.length ? "privateProduct.reopened" : "privateProduct.notDecided")}</p>}
    {comparison.history.length > 0 && <RelianceHistory id={detail.line.id} comparison={comparison} />}
    {canManage && <ProductRelianceForm key={comparison.revision + ":" + comparison.decision?.version}
      id={detail.line.id} comparison={comparison} reload={reload} />}
  </section>;
}
