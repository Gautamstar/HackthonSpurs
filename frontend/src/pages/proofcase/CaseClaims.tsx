import { useEffect, useRef, useState } from "react";
import type { CaseClaim, CaseRow } from "../../api/proofCases";
import { getReviewDetail, type ReviewDetail } from "../../api/reviews";
import { ApiError, describeProblem } from "../../api/client";
import { t } from "../../i18n/messages";
import { ReceiptDecisionForm } from "../ReceiptDecisionForm";
import { SourceLink } from "../fiche/FicheEvidence";
import { term } from "../fiche/labels";

/** Display the exact versioned original claims for row; only a deliberate selection opens its existing decision form. */
export function CaseClaims({ row, canManage, onChange }: { row: CaseRow; canManage: boolean; onChange: () => void }) {
  const [detail, setDetail] = useState<ReviewDetail>();
  const [error, setError] = useState<string>();
  const [busy, setBusy] = useState(false);
  const pending = useRef<AbortController | null>(null);
  useEffect(() => () => { pending.current?.abort(); pending.current = null; }, []);

  /** Resolve the selected assertion against the server before displaying an existing guarded review operation. */
  async function open(claim: CaseClaim) {
    if (pending.current) return;
    const controller = new AbortController();
    pending.current = controller;
    setBusy(true); setError(undefined); setDetail(undefined);
    try {
      const next = await getReviewDetail(row.documentId, claim.assertionId, 0, controller.signal);
      if (controller.signal.aborted) return;
      if (next.documentId.toLowerCase() !== row.documentId.toLowerCase() || next.assertionId !== claim.assertionId ||
          next.version !== claim.version) onChange();
      else setDetail(next);
    } catch (err) { if (!controller.signal.aborted) setError(err instanceof ApiError ? err.problem.code : "unknown_error"); }
    finally {
      if (pending.current === controller) { pending.current = null; setBusy(false); }
    }
  }
  return <details className="case-claims"><summary>{t("proof.claims", row.assertions.length)}</summary>
    <ul>{row.assertions.map(c => <li key={c.assertionId}>
      <strong>{term(c.field)}</strong> · {t("proof.literal", c.assertion.rawValue)} · {c.reviewAction ?
        t("proof.reviewedVersion", t(`receiptReview.action.${c.reviewAction}`), c.version) : t("proof.pending")}
      {c.reviewAction && <p>{t("proof.current", [c.reviewedValue, c.reviewedUnit].filter(Boolean).join(" ") || t("fiche.missing"))}</p>}
      <ul>{c.assertion.evidence.map((e, i) => <li key={i}><SourceLink selection={row} locator={e.locator} /> · <q>{e.excerpt}</q></li>)}</ul>
      {canManage && <button type="button" className="btn" disabled={busy} onClick={() => void open(c)}>
        {t("proof.reviewField", term(c.field))}</button>}
    </li>)}</ul>
    {error && <p role="alert">{describeProblem(error)}</p>}
    {detail && canManage && <section aria-label={t("proof.reviewField", term(detail.source.field))}>
      <h3>{term(detail.source.field)} · {detail.source.rawValue}</h3>
      <ReceiptDecisionForm key={detail.assertionId} detail={detail} refresh={async () => {
        // Reload the case rather than exposing a now-obsolete set of action versions.
        onChange();
        return undefined;
      }} /></section>}
  </details>;
}
