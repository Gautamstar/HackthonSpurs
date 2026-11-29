import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import type { CaseClaim, CaseRow } from "../../api/proofCases";
import { getReviewDetail, type ReviewDetail } from "../../api/reviews";
import { ApiError, describeProblem } from "../../api/client";
import { t } from "../../i18n/messages";
import { ReceiptDecisionForm } from "../ReceiptDecisionForm";
import { term } from "../fiche/labels";
import type { CaseReviewNavigation } from "./useCaseReviewNavigation";

const FEEDBACK = { saved: "proof.reviewSaved", newer: "proof.reviewNewer", changed: "proof.reviewChanged" } as const;

/** Check the returned assertion belongs to the selected receipt and exact claim. */
function exactDetail(detail: ReviewDetail, row: CaseRow, claim: CaseClaim) {
  return detail.documentId.toLowerCase() === row.documentId.toLowerCase() && detail.assertionId === claim.assertionId;
}

/** Present one inline actionable review, restoring the claim button on cancellation and preserving uncertain sends. */
export function CaseClaimReview({ row, claim, buttonId, navigation }: {
  row: CaseRow; claim: CaseClaim; buttonId: string; navigation: CaseReviewNavigation;
}) {
  const active = navigation.activeId === buttonId;
  const blockedByOther = !!navigation.activeId && !active;
  const editorId = buttonId + "-editor";
  const feedback = navigation.feedback?.buttonId === buttonId ? navigation.feedback.result : undefined;
  const [detail, setDetail] = useState<ReviewDetail>();
  const [error, setError] = useState<string>();
  const [locked, setLocked] = useState(false);
  const pending = useRef<AbortController | null>(null);
  const lock = useRef(false);
  const heading = useRef<HTMLHeadingElement>(null);
  const button = useRef<HTMLButtonElement>(null);
  const outcome = detail ? "ready" : error ? "error" : "loading";

  useEffect(() => () => pending.current?.abort(), []);
  useEffect(() => { if (active && outcome !== "loading") heading.current?.focus(); }, [active, outcome]);

  /** Load the selected claim only after explicit activation; do not open an already superseded version. */
  async function open() {
    const controller = new AbortController();
    pending.current?.abort();
    pending.current = controller;
    button.current?.focus({ preventScroll: true });
    setError(undefined); setDetail(undefined);
    navigation.activate(buttonId);
    try {
      const next = await getReviewDetail(row.documentId, claim.assertionId, 0, controller.signal);
      if (controller.signal.aborted) return;
      if (!exactDetail(next, row, claim)) setError("invalid_review_assertion");
      else if (next.version !== claim.version) navigation.complete(buttonId, "changed");
      else setDetail(next);
    } catch (err) {
      if (!controller.signal.aborted) setError(err instanceof ApiError ? err.problem.code : "unknown_error");
    }
  }

  /** Reread the same receipt and assertion after confirmation or a deliberate stale-version refresh. */
  async function refresh() {
    const controller = new AbortController();
    pending.current?.abort();
    pending.current = controller;
    const next = await getReviewDetail(row.documentId, claim.assertionId, 0, controller.signal);
    if (controller.signal.aborted) return;
    if (!exactDetail(next, row, claim)) throw new Error("unexpected_review_assertion");
    setDetail(next);
    return next;
  }

  /** Close the inline editor and return focus, unless a dispatched decision still needs confirmation. */
  function close() {
    if (lock.current) return;
    pending.current?.abort();
    setDetail(undefined); setError(undefined);
    if (detail && detail.version !== claim.version) navigation.complete(buttonId, "changed");
    else navigation.cancel(buttonId);
  }

  /** Handle keyboard dismissal locally without losing an uncertain operation or intercepting other editors. */
  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (active && event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      close();
    }
  }

  return <div className="case-claim-review" onKeyDown={onKeyDown}>
    <button ref={button} id={buttonId} type="button" className="btn" aria-expanded={active}
      aria-controls={active ? editorId : undefined} aria-disabled={blockedByOther || locked || undefined}
      aria-describedby={feedback ? buttonId + "-feedback" : undefined}
      onClick={() => { if (active) close(); else if (!blockedByOther) void open(); }}>
      {t("proof.reviewField", term(claim.field))}
    </button>
    {feedback && <p id={buttonId + "-feedback"} role="status">{t(FEEDBACK[feedback])}</p>}
    {active && <section id={editorId} className="case-review-editor" aria-labelledby={editorId + "-heading"}>
      <h3 id={editorId + "-heading"} tabIndex={-1} ref={heading}>{t("proof.reviewField", term(claim.field))}</h3>
      <p>{t("proof.literal", claim.assertion.rawValue)}</p>
      {detail ? <ReceiptDecisionForm detail={detail} refresh={refresh} contextual={{
        close, lockDismissal: locked => { lock.current = locked; setLocked(locked); },
        confirmed: result => navigation.complete(buttonId, result),
      }} /> : error ? <><p role="alert">{describeProblem(error)}</p>
        <button type="button" className="btn" onClick={() => void open()}>{t("directory.retry")}</button></> :
        <p role="status">{t("receiptReview.loading")}</p>}
      <button type="button" className="btn" aria-disabled={locked || undefined} onClick={close}>{t("proof.closeReview")}</button>
      {locked && <p className="muted">{t("proof.reviewWait")}</p>}
    </section>}
  </div>;
}
