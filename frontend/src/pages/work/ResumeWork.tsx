import { useEffect, useId, useRef, useState } from "react";
import { ApiError, describeProblem } from "../../api/client";
import { readWorkContinuation, sameWorkTarget, type WorkContinuationView } from "../../api/workContinuation";
import { usePrivateQuery } from "../../data/usePrivateQuery";
import { t } from "../../i18n/messages";
import { workHref, workIssueLabel } from "./workTargets";
import "./Work.css";

/** Offer an explicit action for the verified saved target; never replace the current address on page load. */
export function ResumeWork() {
  const title = useId();
  const { state, reload } = usePrivateQuery(readWorkContinuation);
  const [head, setHead] = useState<WorkContinuationView>();
  const [message, setMessage] = useState<"changed" | "error">();
  const [busy, setBusy] = useState(false);
  const request = useRef<AbortController | null>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const recovery = useRef<HTMLAnchorElement>(null);
  const handoff = useRef(false);
  useEffect(() => () => { request.current?.abort(); request.current = null; }, []);

  const current = head ?? (state.kind === "ready" ? state.data : undefined);
  const target = current?.target;
  const ready = current?.state === "ready" && !!target && !!workHref(target);
  const unavailable = current?.state === "unavailable" || current?.state === "ready" && !ready;
  useEffect(() => {
    if (message === "changed" && handoff.current && recovery.current) {
      handoff.current = false;
      recovery.current.focus();
    }
  }, [message, current]);

  /** Recheck the same saved selection on click so a changed or revoked target is not opened. */
  async function resume() {
    if (request.current || !current || !target || !ready) return;
    const controller = new AbortController();
    request.current = controller;
    setBusy(true);
    setMessage(undefined);
    try {
      const latest = await readWorkContinuation(controller.signal);
      if (controller.signal.aborted) return;
      setHead(latest);
      const href = latest.state === "ready" ? workHref(latest.target) : undefined;
      if (href && latest.version === current.version && sameWorkTarget(latest.target, target)) {
        window.location.hash = href;
      } else {
        handoff.current = document.activeElement === trigger.current;
        setMessage("changed");
      }
    } catch (error) {
      if (!controller.signal.aborted && !(error instanceof ApiError && error.problem.status === 401)) setMessage("error");
    } finally {
      if (request.current === controller) {
        request.current = null;
        if (!controller.signal.aborted) setBusy(false);
      }
    }
  }

  if (!ready && !unavailable && !message && state.kind !== "error") return null;
  return <section className="panel work-banner" aria-labelledby={title}>
    <div>
      <h2 id={title}>{t("work.title")}</h2>
      {target && ready && <p>{target.kind === "exception" ? t("work.summaryException", workIssueLabel(target.issueCode)) :
        t(target.kind === "review" ? "work.summaryReview" : "work.summaryRow")}</p>}
      {unavailable && <p role={message === "changed" ? "status" : undefined}>{t("work.unavailable")}</p>}
      {message === "changed" && !unavailable && <p role="status">{t("work.resumeChanged")}</p>}
      {message === "error" && <p role="alert">{t("work.resumeError")}</p>}
      {state.kind === "error" && !current && <p role="alert">{describeProblem(state.code)}</p>}
    </div>
    {ready && <button ref={trigger} className="btn btn--primary" type="button" aria-disabled={busy} onClick={() => void resume()}>
      {t(busy ? "work.opening" : "work.resume")}
    </button>}
    {(unavailable || !ready && message === "changed") && <a ref={recovery} href="#/exceptions">{t("work.browseExceptions")}</a>}
    {state.kind === "error" && !current && <button className="btn" type="button" onClick={reload}>{t("work.reload")}</button>}
  </section>;
}
