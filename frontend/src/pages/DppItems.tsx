import { canApprove, type PassportItem, type Status } from "../data/dpp/items";
import { t as msg, type MessageKey } from "../i18n/messages";
import { DppSource } from "./DppSources";

const STATUS: Record<Status, MessageKey> = {
  found: "dpp.status.found", partial: "dpp.status.partial", missing: "dpp.status.missing", conflict: "dpp.status.conflict",
  incomplete: "dpp.status.incomplete",
};
const STAMP: Record<Status, string> = {
  found: "pending", partial: "pending", incomplete: "pending", missing: "missing", conflict: "flagged",
};

/** The buyer's requested items, each with its sources, what is still open, and the approval step. */
export function DppItems({ items, isApproved, approve }: {
  items: PassportItem[];
  isApproved: (item: PassportItem) => boolean;
  approve: (item: PassportItem, yes: boolean) => void;
}) {
  return (
    <ol className="dpp__items">
      {items.map((item) => {
        const approved = isApproved(item);
        return (
          <li key={item.id} className="panel dpp__item">
            <div className="dpp__item-head">
              <h3>{msg(item.title)}</h3>
              <span className={`stamp pp__status pp__status--${approved ? "verified" : STAMP[item.status]}`}>
                {msg(approved ? (item.status === "partial" ? "dpp.status.approvedPart" : "dpp.status.approved") : STATUS[item.status])}
              </span>
            </div>
            {item.facts.length ? (
              <ul className="dpp__facts">
                {item.facts.map((f, i) => (
                  <li key={i}>
                    {f.label && <span className="dpp__label">{f.label}</span>}
                    {item.id !== "evidence" && <span className="dpp__value">{f.value}</span>}
                    <DppSource source={f.source} />
                  </li>
                ))}
              </ul>
            ) : null}
            {item.gap && <p className="dpp__gap"><strong>{msg("dpp.open")}</strong> {item.gap}</p>}
            {canApprove(item) && (
              <button type="button" className={approved ? "btn btn--quiet" : "btn"} onClick={() => approve(item, !approved)}
                aria-label={`${msg(approved ? "dpp.undo" : "dpp.approve")}: ${msg(item.title)}`}>
                {msg(approved ? "dpp.undo" : "dpp.approve")}
              </button>
            )}
          </li>
        );
      })}
    </ol>
  );
}
