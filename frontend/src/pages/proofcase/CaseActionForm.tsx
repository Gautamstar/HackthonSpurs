import { useEffect, useRef, useState, type FormEvent } from "react";
import { ApiError, describeProblem } from "../../api/client";
import { postProofCase, type CaseAction, type CaseRequest, type ProofCaseView } from "../../api/proofCases";
import { t } from "../../i18n/messages";
import { isReceiptId } from "../../data/receiptRoutes";
import { AdoptChoice, CaseSelection } from "./CaseSelection";
import { CaseReliance, type RelianceOperands } from "./CaseReliance";

/** Submit a single explicitly selected, reasoned action; never reuse a key for a changed intent or retry a stale version. */
export function CaseActionForm({ view, url, complete, reload }: {
  view: ProofCaseView; url: string; complete: (action: CaseAction) => void; reload: () => void;
}) {
  const [action, setAction] = useState<CaseAction>();
  const [reason, setReason] = useState("");
  const [ids, setIds] = useState<string[]>([]);
  const [adopt, setAdopt] = useState(false);
  const [reliance, setReliance] = useState<RelianceOperands>();
  const [failed, setFailed] = useState<{ code: string; stale: boolean }>();
  const [uncertain, setUncertain] = useState<CaseRequest>();
  const [busy, setBusy] = useState(false);
  const inFlight = useRef<AbortController | null>(null);
  useEffect(() => () => { inFlight.current?.abort(); inFlight.current = null; }, []);
  const row = action === "establish" ? view.target : view.source;
  const legacy = action === "establish" && view.baseline.kind === "legacy";
  const valid = !!action && view.availableActions.includes(action) && !!reason.trim() &&
    (action === "rely" ? !!reliance : !!row && ids.length > 0) &&
    (!legacy || adopt && !!view.baseline.lineId) && (action !== "renew" || !!view.renewableLinkId);

  /** Send the exact frozen request, distinguishing an uncertain delivery from an explicit server refusal. */
  async function send(request: CaseRequest) {
    if (inFlight.current) return;
    const controller = new AbortController();
    inFlight.current = controller;
    setBusy(true); setFailed(undefined);
    try {
      const receipt = await postProofCase(url, request, controller.signal);
      if (controller.signal.aborted) return;
      if (receipt.operationId !== request.operationId || receipt.action !== request.action || !isReceiptId(receipt.eventId) ||
          !isReceiptId(receipt.lineId)) throw new Error("unexpected_receipt");
      setUncertain(undefined); complete(receipt.action);
    } catch (err) {
      if (controller.signal.aborted) return;
      if (err instanceof ApiError && [400, 401, 403, 404, 409, 413].includes(err.problem.status)) {
        setUncertain(undefined); setFailed({ code: err.problem.code, stale: err.problem.status === 409 });
      } else { setUncertain(request); setFailed({ code: "unknown_error", stale: false }); }
    } finally { if (inFlight.current === controller) { inFlight.current = null; setBusy(false); } }
  }

  /** Capture displayed versions, deliberately checked claims and rationale from the confirmed form submission. */
  function submit(e: FormEvent) {
    e.preventDefault();
    if (!action || !valid || uncertain || failed?.stale) return;
    const operands = action === "rely" ? reliance : { assertions: row!.assertions.filter(c => ids.includes(c.assertionId))
      .map(c => ({ assertionId: c.assertionId, version: c.version })) };
    void send({ ...operands, caseId: view.caseId, expectedDigest: view.expectedDigest, action, reason: reason.trim(),
      operationId: crypto.randomUUID(), ...(legacy ? { legacyLineId: view.baseline.lineId! } : {}),
      ...(action === "renew" ? { linkId: view.renewableLinkId! } : {}) });
  }
  return <form onSubmit={submit} aria-label={t("proof.action")}><fieldset disabled={busy || !!uncertain || failed?.stale}>
    <legend>{t("proof.action")}</legend><label>{t("proof.intent")} <select value={action ?? ""} onChange={e => {
      setAction(e.target.value as CaseAction || undefined); setIds([]); setAdopt(false); setReliance(undefined); setReason("");
    }}><option value="">{t("proof.select")}</option>{view.availableActions.map(a =>
        <option key={a} value={a}>{t(`proof.action.${a}`)}</option>)}</select></label>
    {action && <><p>{t(`proof.explain.${action}`)}</p>
      {action === "rely" ? <CaseReliance view={view} change={setReliance} /> :
        row && <CaseSelection row={row} values={ids} select={setIds} />}
      {legacy && <AdoptChoice view={view} chosen={adopt} setChosen={setAdopt} />}
      <label>{t("proof.reason")}<textarea value={reason} required maxLength={500} onChange={e => setReason(e.target.value)} /></label>
      <button className="btn btn--primary" type="submit" disabled={!valid}>{t(`proof.action.${action}`)}</button></>}
  </fieldset>
  {failed && <p role="alert">{failed.code === "proof_case_changed" ? t("proof.changed") : describeProblem(failed.code)}</p>}
  {uncertain && <><p>{t("proof.uncertain")}</p><button className="btn" disabled={busy} type="button"
    onClick={() => void send(uncertain)}>{t("receiptReview.retrySame")}</button></>}
  {failed?.stale && <button type="button" className="btn" onClick={reload}>{t("proof.reload")}</button>}
  </form>;
}
