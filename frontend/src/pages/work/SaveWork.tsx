import { useId, useState } from "react";
import { describeProblem } from "../../api/client";
import type { RowSelection } from "../../api/observations";
import { sameWorkTarget, type WorkTarget } from "../../api/workContinuation";
import { t } from "../../i18n/messages";
import { useWorkEditor } from "./useWorkEditor";
import { isWorkIssue, workIssueLabel } from "./workTargets";
import "./Work.css";

/** Keep the requested exception visible on its exact current row, or disclose that it no longer resolves. */
export function SelectedWorkIssue({ code, issues }: { code: string | null; issues: string[] }) {
  return code && isWorkIssue(code) && issues.includes(code) ?
    <aside className="work-selected" aria-label={t("work.selectedIssue")}>
      <h2>{t("work.selectedIssue")}</h2><p>{workIssueLabel(code)}</p>
    </aside> : <p role="alert">{t("work.issueGone")}</p>;
}

/** Save this current physical row or one of its stamped actionable exceptions after an explicit choice. */
export function SaveWork({ selection, issues, initialIssue }: { selection: RowSelection; issues: string[]; initialIssue?: string }) {
  const title = useId();
  const reasons = [...new Set(issues.filter(isWorkIssue))];
  const [reason, setReason] = useState(initialIssue && reasons.some(item => item === initialIssue) ? initialIssue : "");
  const { head, state, reload, save, retry } = useWorkEditor();
  const target: WorkTarget = reason && isWorkIssue(reason) && reasons.includes(reason) ?
    { ...selection, kind: "exception", issueCode: reason } : { ...selection, kind: "row" };
  const saved = !!head && head.state === "ready" && sameWorkTarget(head.target, target);
  const canSubmit = !!head && head.state !== "read_only" && (state.kind === "idle" || state.kind === "saved");
  const rejected = "code" in state;

  if (head?.state === "read_only") return null;
  return <section className="work-save" aria-labelledby={title}>
    <h2 id={title}>{t("work.forLater")}</h2>
    <p className="muted">{t("work.saveHelp")}</p>
    {reasons.length > 0 && <label className="work-save__choice">{t("work.choose")}
      <select value={reason} disabled={!canSubmit} onChange={event => setReason(event.target.value)}>
        <option value="">{t("work.thisRow")}</option>
        {reasons.map(issue => <option key={issue} value={issue}>{workIssueLabel(issue)}</option>)}
      </select>
    </label>}
    <button className="btn" type="button" aria-disabled={!canSubmit || saved}
      onClick={() => { if (canSubmit && !saved) save(target); }}>
      {t("work.save")}
    </button>
    {saved && canSubmit && <p role="status">{t("work.saved")}</p>}
    {state.kind === "loading" && <p role="status">{t("work.loading")}</p>}
    {state.kind === "saving" && <p role="status">{t("work.saving")}</p>}
    {(rejected || state.kind === "changed") && <>
      <p role="alert">{rejected ? describeProblem(state.code) : t("work.savedHeadChanged")}</p>
      <button className="btn" type="button" onClick={() => void reload()}>{t("work.reload")}</button>
    </>}
    {state.kind === "uncertain" && <>
      <p role="alert">{t("work.uncertain")}</p>
      <button className="btn" type="button" onClick={retry}>{t("work.retrySame")}</button>
    </>}
  </section>;
}
