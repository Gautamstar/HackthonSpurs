import type { Issue } from "../data/intake/issues";

/** Problems found in the selected document, shown beside its source text. */
export function ReviewIssues({ issues }: { issues: Issue[] }) {
  if (!issues.length) return null;
  return (
    <ul className="rq__issues" aria-label="Problems found in this document">
      {issues.map((i, n) => (
        <li key={`${n}-${i.title}`}>
          <span className={`stamp finding__sev finding__sev--${i.severity}`}>{i.severity === "high" ? "High" : "Medium"}</span>
          <strong>{i.title}</strong>
          <span className="small">
            {i.body} {i.nextStep}
          </span>
          <span className="muted small">
            Sources: {[...new Set(i.sources.map((s) => `${s.file}, ${s.where}`))].join("; ")}
          </span>
        </li>
      ))}
    </ul>
  );
}
