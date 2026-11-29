import { useCallback, useEffect, useRef, useState } from "react";
import { getJson } from "../../api/client";
import { caseUrl, sameCaseRow, validCaseRow, type CaseAction, type CaseRow, type ProofCaseView } from "../../api/proofCases";
import type { RowSelection } from "../../api/observations";
import { followFicheLink } from "../../data/ficheNavigation";
import { isAssertionId } from "../../data/receiptRoutes";
import type { TrackerOrigin } from "../../data/trackerNavigation";
import { usePrivateQuery } from "../../data/usePrivateQuery";
import { getLanguage } from "../../i18n/locale";
import { t, type MessageKey } from "../../i18n/messages";
import { SourceLink } from "../fiche/FicheEvidence";
import { ReadProblem } from "../fiche/ReadProblem";
import { CaseActionForm } from "./CaseActionForm";
import { CaseOriginConflict } from "./CaseOriginConflict";
import { CaseSelectedOriginConflict } from "./CaseSelectedOriginConflict";
import { CaseClaims } from "./CaseClaims";
import { useCaseReviewNavigation, type CaseReviewNavigation } from "./useCaseReviewNavigation";
import "./proofCase.css";

const reasons = {
  proof_case_disabled: "proof.disabled", proof_case_row_not_reviewable: "proof.notReviewable",
  proof_case_identity_review_required: "proof.identityNeeded", proof_case_baseline_required: "proof.baselineNeeded",
  proof_case_source_required: "proof.sourceNeeded", proof_case_source_unconfirmed: "proof.sourceUnconfirmed",
  proof_case_source_requires_renewal: "proof.mustRenew", proof_case_baseline_ambiguous: "proof.ambiguous",
  proof_case_baseline_inactive: "proof.inactive", proof_case_source_already_linked: "proof.already",
} satisfies Record<string, MessageKey>;

const selectedOriginConflict = "applicability_origin_conflict";

/** Render the exact inspected operand and the assertions that were actually attributed to it. */
function Operand({ row, source, manage, review }: { row: CaseRow; source?: boolean; manage: boolean; review: CaseReviewNavigation }) {
  return <section><h2>{t(source ? "proof.source" : "proof.target")}</h2>
    <p><strong>{[row.productKey, row.revision, row.lineKey, row.partId].filter(Boolean).join(" · ") || t("fiche.rowFallback")}</strong></p>
    {(row.supplierId || row.lotId) && <p>{[row.supplierId, row.lotId].filter(Boolean).join(" · ")}</p>}
    <SourceLink locator={row.locator} selection={row} />
    <CaseClaims row={row} canManage={manage} operand={source ? "source" : "target"} navigation={review} /></section>;
}

/** Open a deliberate proof task without changing any row on entry, and keep successful history distinct from proposals. */
export function ProofCasePanel({ target, source, canManage, backHref, tracker }: {
  target: RowSelection; source?: RowSelection; canManage: boolean; backHref: string; tracker?: TrackerOrigin;
}) {
  const url = caseUrl(target, source);
  const read = useCallback((signal: AbortSignal) => getJson<ProofCaseView>(url, signal), [url]);
  const { state, reload } = usePrivateQuery(read);
  const [success, setSuccess] = useState<CaseAction>();
  const title = useRef<HTMLHeadingElement>(null);
  useEffect(() => { title.current?.focus(); }, [url]);
  const view = state.kind === "ready" ? state.data : undefined;
  const valid = view && isAssertionId(view.caseId) && isAssertionId(view.expectedDigest) &&
    view.target?.kind === "material" && validCaseRow(view.target) && sameCaseRow(view.target, target) &&
    (!tracker || view.target.sourceFingerprint === tracker.focus.pin.sourceFingerprint) &&
    (source ? view.source?.kind === "declaration" && validCaseRow(view.source) && sameCaseRow(view.source, source) : !view.source);
  const blockedPair = view?.blockers.includes(selectedOriginConflict);
  const displayedBlockers = view?.blockers.filter(blocker => blocker !== selectedOriginConflict) ?? [];
  const actionView = view && blockedPair ? { ...view, availableActions: view.availableActions.filter(action =>
    action !== "link" && action !== "renew" && (action !== "rely" || !!view.proof?.comparisons.length)) } : view;
  const review = useCaseReviewNavigation(!!valid, reload, title);
  return <article onClick={followFicheLink} className="panel fiche proof-case"><a data-fiche-return href={backHref}>{t("fiche.backRow")}</a>
    <h1 ref={title} tabIndex={-1}>{t("proof.title")}</h1><p>{t("proof.intro")}</p>
    {success && <p role="status">{t("proof.saved", t(`proof.action.${success}`))}</p>}
    {state.kind === "error" ? <ReadProblem code={state.code} retry={reload} /> : view && !valid ?
      <p role="alert">{t("proof.invalid")}</p> : view ? <>
        {blockedPair && <CaseSelectedOriginConflict target={view.target} source={view.source} tracker={tracker} />}
        <Operand key={view.caseId + view.expectedDigest} row={view.target} manage={canManage} review={review} />
        {view.source && <Operand key={"source:" + view.caseId + view.expectedDigest} row={view.source} source manage={canManage} review={review} />}
        <CaseOriginConflict proof={view.proof} />
        <h2>{t("proof.state")}</h2><p>{t(`proof.baseline.${view.baseline.kind}`)}</p>
        {displayedBlockers.length > 0 && <ul>{displayedBlockers.map(b => <li key={b}>{Object.prototype.hasOwnProperty.call(reasons, b) ?
          t(reasons[b as keyof typeof reasons]) : t("fiche.otherCode", b)}</li>)}</ul>}
        {canManage && actionView?.writesEnabled && actionView.availableActions.length > 0 &&
          <div hidden={!!review.activeId}><CaseActionForm key={view.caseId + view.expectedDigest} view={actionView} url={url} reload={reload}
            complete={action => { setSuccess(action); reload(); }} /></div>}
        {!canManage && <p>{t("proof.readOnly")}</p>}
        {view.events.length > 0 && <details><summary>{t("proof.history")}</summary>
          {view.eventsTruncated && <p>{t("fiche.limited")}</p>}
          <ol>{view.events.map(evt => <li key={evt.eventId}><strong>{t(`proof.action.${evt.action}`)}</strong> ·
            <time dateTime={evt.recordedAt}>{new Date(evt.recordedAt).toLocaleString(getLanguage())}</time>
            <p>{evt.reason}</p><small>{t("proof.actor", evt.actorId)}</small></li>)}</ol></details>}
        {view.baseline.lineId && <a href={"#/products/line/" + encodeURIComponent(view.baseline.lineId)}>{t("proof.inspectBaseline")}</a>}
      </> : <p role="status">{t("fiche.loading")}</p>}</article>;
}
