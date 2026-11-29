import { useState } from "react";
import { ApiError, describeProblem } from "../api/client";
import { getReviewDetail, type ReviewDetail, type StoredDecision } from "../api/reviews";
import { getLanguage } from "../i18n/locale";
import { t } from "../i18n/messages";

/** Present persisted event metadata and any human-entered correction or reason, never the untrusted body of an error. */
function HistoryEvent({ decision }: { decision: StoredDecision }) {
  return <li>
    <strong>{t("receiptReview.version", decision.version)} · {t(`receiptReview.action.${decision.action}`)}</strong>
    <div>{t("receiptReview.actor", decision.actorId)} · <time dateTime={decision.decidedAt}>{
      new Date(decision.decidedAt).toLocaleString(getLanguage())
    }</time></div>
    {decision.correctedValue !== null && <p className="receipt-review__literal">{t("receiptReview.humanValue")}: {decision.correctedValue} {decision.correctedUnit}</p>}
    {decision.reason !== null && <p className="receipt-review__literal">{t("receiptReview.reason")}: {decision.reason}</p>}
  </li>;
}

/** Show a version-pinned audit history, loading older pages from the supplied receipt and assertion. */
export function ReceiptHistory({ detail }: { detail: ReviewDetail }) {
  const [page, setPage] = useState({ items: detail.history, next: detail.nextAfterVersion });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string>();

  /** Fetch the next ascending page; a newer head never silently changes what's being reviewed. */
  async function loadMore() {
    if (busy || page.next === null) return;
    setBusy(true);
    setError(undefined);
    try {
      const more = await getReviewDetail(detail.documentId, detail.assertionId, page.next);
      if (more.nextAfterVersion !== null && more.nextAfterVersion <= page.next) throw new Error("invalid_review_cursor");
      setPage({ items: [...page.items, ...more.history.filter((event) => event.version <= detail.version)],
        next: more.nextAfterVersion !== null && more.nextAfterVersion < detail.version ? more.nextAfterVersion : null });
    } catch (err) {
      setError(err instanceof ApiError ? err.problem.code : "unknown_error");
    } finally {
      setBusy(false);
    }
  }

  return <details className="receipt-review__history">
    <summary>{t("receiptReview.history")}</summary>
    {!page.items.length && <p>{t("receiptReview.noHistory")}</p>}
    <ol>{page.items.map((decision) => <HistoryEvent key={decision.version} decision={decision} />)}</ol>
    {error && <p role="alert">{describeProblem(error)}</p>}
    {page.next !== null && <button type="button" className="btn btn--sm" disabled={busy} onClick={loadMore}>
      {t("receiptReview.moreHistory")}
    </button>}
  </details>;
}
