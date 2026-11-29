import { LocalChecksHelp } from "../components/LocalChecksHelp";
import { sourceHref } from "../data/sourceHref";
import type { Finding } from "../data/types";
import { t as msg } from "../i18n/messages";

/** Findings with their next step and the places in the documents they rest on. */
export function FindingList({ findings, onForget }: { findings: Finding[]; onForget?: (id: string) => void }) {
  if (!findings.length) return <p className="muted">{msg("intake.noneFound")}</p>;
  return (
    <ul className="pr__list">
      {findings.map((f) => (
        <li key={f.code}>
          <span className={`stamp pr__tone--${f.severity}`}>{msg(f.severity === "high" ? "intake.high" : "intake.medium")}</span>
          <h3>{f.title}</h3>
          <p>{f.body}</p>
          <p><strong>{msg("intake.nextStep")}</strong> {f.nextStep}</p>
          <p className="pr__sources small">
            {[...new Map(f.sources.map((s) => [`${s.documentId ?? s.file}|${s.where}`, s])).entries()].map(([key, s]) => (
              <a key={key} href={sourceHref(s)} className="pr__file">{s.file}, {s.where}</a>
            ))}
          </p>
          {onForget && <ForgetSources finding={f} onForget={onForget} />}
        </li>
      ))}
    </ul>
  );
}

/** Offer to stop scanning the uploads a finding rests on, for a test file or one that no longer matters. */
function ForgetSources({ finding, onForget }: { finding: Finding; onForget: (id: string) => void }) {
  const ids = [...new Set(finding.sources.flatMap((s) => (s.documentId ? [s.documentId] : [])))];
  if (!ids.length) return null;
  return (
    <div className="local-check-actions"><button type="button" className="btn btn--sm btn--ghost pr__forget"
      onClick={() => ids.forEach(onForget)}>
      {msg(ids.length > 1 ? "links.forgetMany" : "links.forget", ids.length)}
    </button><LocalChecksHelp text={msg("links.forgetHint")} label={msg("links.help")} /></div>
  );
}
