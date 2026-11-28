import type { Issue } from "../data/intake/issues";
import { t as msg } from "../i18n/messages";

/** Problems found in the selected document, shown beside its source text. */
export function ReviewIssues({ issues }: { issues: Issue[] }) {
  if (!issues.length) return null;
  return (
    <ul className="rq__issues" aria-label={msg("intake.problemsInDocument")}>
      {issues.map((i, n) => (
        <li key={`${n}-${i.title}`}>
          <span className={`stamp finding__sev finding__sev--${i.severity}`}>{msg(i.severity === "high" ? "intake.high" : "intake.medium")}</span>
          <strong>{i.title}</strong>
          <span className="small">
            {i.body} {i.nextStep}
          </span>
          <span className="muted small">
            {msg("intake.sourcesList", [...new Set(i.sources.map((s) => `${s.file}, ${s.where}`))].join("; "))}
          </span>
        </li>
      ))}
    </ul>
  );
}
