import { useRef, useState, type FormEvent } from "react";
import { ApiError, describeProblem } from "../api/client";
import { postReviewDecision, type DecisionRequest, type ReviewAction, type ReviewDetail } from "../api/reviews";
import { isMeasured } from "../data/reviews";
import { t } from "../i18n/messages";

/** Record one deliberate action against the displayed server version and retain an uncertain request for exact replay. */
export function ReceiptDecisionForm({ detail, refresh }: {
  detail: ReviewDetail;
  refresh: () => Promise<ReviewDetail | undefined>;
}) {
  const [correcting, setCorrecting] = useState(false);
  const [value, setValue] = useState("");
  const [unit, setUnit] = useState("");
  const [reason, setReason] = useState("");
  const [attempt, setAttempt] = useState<DecisionRequest>();
  const [error, setError] = useState<{ code: string; reload: boolean }>();
  const [outcome, setOutcome] = useState<"saved" | "newer">();
  const [busy, setBusy] = useState(false);
  const inFlight = useRef(false);
  const supported = detail.source.status === "candidate" && detail.source.normalizedValue !== null;
  const measured = isMeasured(detail.source.field);

  /** Confirm the latest head after a write; reload errors do not imply an approval. */
  async function readHead() {
    try {
      return await refresh();
    } catch (err) {
      setError({ code: err instanceof ApiError ? err.problem.code : "unknown_error", reload: true });
    }
  }

  /** Send an exact request, preserving the UUID and payload only when delivery remains uncertain. */
  async function send(request: DecisionRequest) {
    if (inFlight.current) return;
    inFlight.current = true;
    setBusy(true);
    setError(undefined);
    setOutcome(undefined);
    try {
      const saved = await postReviewDecision(detail.documentId, detail.assertionId, request);
      setAttempt(undefined);
      setCorrecting(false);
      setValue("");
      setUnit("");
      setReason("");
      const head = await readHead();
      if (head?.latestDecision?.operationId === saved.operationId) setOutcome("saved");
      else if (head && head.version > saved.version) setOutcome("newer");
      else if (head) setError({ code: "unknown_error", reload: true });
    } catch (err) {
      const status = err instanceof ApiError ? err.problem.status : 0;
      const code = err instanceof ApiError ? err.problem.code : "unknown_error";
      setAttempt(status === 0 || status >= 500 ? request : undefined);
      setError({ code, reload: status === 409 || status === 403 });
    } finally {
      setBusy(false);
      inFlight.current = false;
    }
  }

  /** Start a new action with the current displayed version, supplying correction data only for corrections. */
  function decide(action: ReviewAction) {
    if (busy || attempt || error?.reload || ((action === "accept" || action === "correct") && !supported)) return;
    const input: DecisionRequest = { action, expectedVersion: detail.version, operationId: crypto.randomUUID() };
    if (reason.trim()) input.reason = reason.trim();
    if (action === "correct") {
      if (!value.trim() || !input.reason || (measured && !unit.trim())) return;
      input.correctedValue = value.trim();
      if (measured) input.correctedUnit = unit.trim();
    }
    void send(input);
  }

  /** Replace a stale head before allowing another explicit action; never reissue a conflict automatically. */
  async function reload() {
    if (inFlight.current) return;
    inFlight.current = true;
    setBusy(true);
    setError(undefined);
    setOutcome(undefined);
    await readHead();
    setBusy(false);
    inFlight.current = false;
  }

  /** Submit the correction form for the currently displayed assertion. */
  function submit(event: FormEvent) {
    event.preventDefault();
    decide("correct");
  }

  const disabled = busy || Boolean(attempt || error?.reload);
  return <form className="receipt-review__decision" onSubmit={submit}>
    {!supported && <p>{t("receiptReview.unsupportedActions")}</p>}
    <fieldset disabled={disabled}>
      {correcting && <>
        <label>{t("receiptReview.correctedValue")} <input value={value} required maxLength={512}
          onChange={(event) => setValue(event.target.value)} aria-describedby={measured ? "receipt-review-measure-help" : undefined} /></label>
        {measured && <>
          <label>{t("receiptReview.correctedUnit")} <input value={unit} required maxLength={32}
            onChange={(event) => setUnit(event.target.value)} /></label>
          <p id="receipt-review-measure-help">{t("receiptReview.measureHelp")}</p>
        </>}
      </>}
      <label>{t("receiptReview.reason")} <input value={reason} required={correcting} maxLength={500}
        onChange={(event) => setReason(event.target.value)} /></label>
      <div className="field__actions">
        {correcting ? <>
          <button type="submit" className="btn btn--primary">{t("receiptReview.saveCorrection")}</button>
          <button type="button" className="btn" onClick={() => setCorrecting(false)}>{t("receiptReview.cancel")}</button>
        </> : <>
          <button type="button" className="btn" disabled={!supported} onClick={() => decide("accept")}>{t("receiptReview.action.accept")}</button>
          <button type="button" className="btn" disabled={!supported} onClick={() => setCorrecting(true)}>{t("receiptReview.action.correct")}</button>
          <button type="button" className="btn" onClick={() => decide("reject")}>{t("receiptReview.action.reject")}</button>
          <button type="button" className="btn" onClick={() => decide("unresolved")}>{t("receiptReview.action.unresolved")}</button>
        </>}
      </div>
    </fieldset>
    {busy && <p role="status">{t("receiptReview.confirming")}</p>}
    {outcome && <p role="status">{t(`receiptReview.${outcome}`)}</p>}
    {detail.latestDecision && <p className="notice">{t(detail.latestDecision.action === "accept" || detail.latestDecision.action === "correct" ? "hybrid.reviewBoundary" : "hybrid.unresolvedBoundary")}</p>}
    {error && <p role="alert">{t("receiptReview.notConfirmed")} {describeProblem(error.code)}</p>}
    {attempt && <button type="button" className="btn" disabled={busy} onClick={() => void send(attempt)}>{t("receiptReview.retrySame")}</button>}
    {error?.reload && <button type="button" className="btn" disabled={busy} onClick={reload}>{t("receiptReview.reloadLatest")}</button>}
  </form>;
}
