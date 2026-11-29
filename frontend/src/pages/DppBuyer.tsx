import type { PassportItem } from "../data/dpp/items";
import { t as msg } from "../i18n/messages";
import { DppSource } from "./DppSources";

/** The supporting documents behind approved answers only, one line per file. */
function evidenceOf(items: PassportItem[]) {
  const files = items.flatMap((i) => i.facts.map((f) => f.source));
  return [...new Map(files.map((s) => [s.file, s])).values()];
}

/** What a buyer would receive: approved answers with sources, everything else plainly not provided. */
export function DppBuyer({ productId, items, isApproved }: {
  productId: string; items: PassportItem[]; isApproved: (item: PassportItem) => boolean;
}) {
  const answers = items.filter((i) => i.id !== "evidence");
  const evidence = evidenceOf(answers.filter(isApproved));
  return (
    <article className="panel dpp__buyer" aria-labelledby="dpp-buyer-title">
      <h2 id="dpp-buyer-title">{msg("dpp.buyerTitle", productId)}</h2>
      <p className="muted small">{msg("dpp.buyerNote")}</p>
      <ol>
        {items.map((item) => {
          // The file list follows the other approvals, and still needs its own.
          const approved = isApproved(item) && (item.id !== "evidence" || evidence.length > 0);
          return (
            <li key={item.id}>
              <h3>{msg(item.title)}</h3>
              {!approved ? <p className="muted">{msg("dpp.notProvided")}</p> : (
                <ul className="dpp__facts">
                  {item.id === "evidence"
                    ? evidence.map((s) => <li key={s.file}><DppSource source={s} /></li>)
                    : item.facts.map((f, i) => (
                      <li key={i}>
                        {f.label && <span className="dpp__label">{f.label}</span>}
                        <span className="dpp__value">{f.value}</span>
                        <DppSource source={f.source} />
                      </li>
                    ))}
                </ul>
              )}
              {approved && item.status === "partial" && item.id !== "evidence" &&
                <p className="dpp__gap">{msg("dpp.stillCollecting")}</p>}
            </li>
          );
        })}
      </ol>
    </article>
  );
}
