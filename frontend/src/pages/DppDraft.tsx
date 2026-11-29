import type { DraftProblem } from "../data/dpp/draft";
import { t as msg } from "../i18n/messages";
import { DppSource } from "./DppSources";

/** Values in an earlier draft that the uploaded documents contradict. */
export function DppDraft({ problems }: { problems: DraftProblem[] }) {
  if (!problems.length) return null;
  return (
    <section className="panel dpp__draft" aria-labelledby="dpp-draft-title">
      <h2 id="dpp-draft-title">{msg("dpp.draftTitle", problems.length)}</h2>
      <p className="muted small">{msg("dpp.draftNote")}</p>
      <ul>
        {problems.map((p, i) => (
          <li key={i}>
            <h3>{p.field}</h3>
            <p><span className="dpp__label">{msg("dpp.draftSays")}</span> {p.written}</p>
            <p>{p.why}</p>
            <p className="dpp__sources">{p.sources.map((s, j) => <DppSource key={j} source={s} />)}</p>
          </li>
        ))}
      </ul>
    </section>
  );
}
