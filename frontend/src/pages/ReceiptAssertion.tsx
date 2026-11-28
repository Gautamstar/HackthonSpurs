import { useEffect, useRef, useState } from "react";
import { ApiError, describeProblem } from "../api/client";
import { getReviewDetail, type ReviewDetail, type ReviewSummary } from "../api/reviews";
import { reviewedValue } from "../data/reviews";
import { t } from "../i18n/messages";
import { ReceiptDecisionForm } from "./ReceiptDecisionForm";
import { ReceiptHistory } from "./ReceiptHistory";
import { ReceiptSource } from "./ReceiptSource";

/** Read one assertion directly (including saved historical IDs), show its source and current server decision. */
export function ReceiptAssertion({ receipt, assertion, canReview, onHead }: {
  receipt: string; assertion: string; canReview: boolean; onHead: (head: ReviewSummary) => void;
}) {
  const [detail, setDetail] = useState<ReviewDetail>();
  const [error, setError] = useState<string>();
  const [revision, setRevision] = useState(0);
  const controllerRef = useRef<AbortController>(null);

  useEffect(() => {
    const controller = new AbortController();
    controllerRef.current = controller;
    getReviewDetail(receipt, assertion, 0, controller.signal).then((result) => {
      if (!controller.signal.aborted) setDetail(result);
    }).catch((err: unknown) => {
      if (!controller.signal.aborted) setError(err instanceof ApiError ? err.problem.code : "unknown_error");
    });
    return () => controller.abort();
  }, [receipt, assertion, revision]);

  /** Reload the currently opened head after a write or a deliberate conflict refresh. */
  async function refresh() {
    const signal = controllerRef.current?.signal;
    if (signal?.aborted) return;
    const head = await getReviewDetail(receipt, assertion, 0, signal);
    if (signal?.aborted) return;
    setDetail(head);
    onHead(head);
    return head;
  }

  if (error) return <div className="panel">
    <p role="alert">{describeProblem(error)}</p>
    <button type="button" className="btn" onClick={() => {
      setError(undefined);
      setRevision((current) => current + 1);
    }}>{t("receiptReview.reloadLatest")}</button>
  </div>;
  if (!detail) return <p role="status">{t("receiptReview.loading")}</p>;
  const value = reviewedValue(detail);
  return <>
    <ReceiptSource receipt={receipt} source={detail.source} />
    <section className="rq__fields" aria-labelledby="receipt-review-values" data-assertion-id={detail.assertionId}>
      <div className="rq__fields-head"><h2 className="rq__colhead" id="receipt-review-values">
        {t(`receiptReview.field.${detail.source.field}`)}
      </h2></div>
      <div className="receipt-review__body">
        <dl>
          <dt>{t("receiptReview.latest")}</dt><dd>{
            detail.latestDecision ? t(`receiptReview.action.${detail.latestDecision.action}`) : t("receiptReview.unreviewed")
          } · {t("receiptReview.version", detail.version)}</dd>
          <dt>{t("receiptReview.humanValue")}</dt>
          <dd className="receipt-review__literal" data-reviewed-value>
            {value?.value ?? t("receiptReview.noReviewedValue")} {value?.unit}
          </dd>
        </dl>
        {!canReview && <p>{t("receiptReview.readOnly")}</p>}
        {canReview && <ReceiptDecisionForm detail={detail} refresh={refresh} />}
        <ReceiptHistory key={detail.version} detail={detail} />
      </div>
    </section>
  </>;
}
