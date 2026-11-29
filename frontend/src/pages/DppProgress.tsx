import { canApprove, type PassportItem } from "../data/dpp/items";
import { t as msg } from "../i18n/messages";

/** How far the buyer's request is answered: approved, waiting, disputed and not available. */
export function DppProgress({ items, isApproved }: { items: PassportItem[]; isApproved: (item: PassportItem) => boolean }) {
  const approved = items.filter(isApproved).length;
  const segments = [
    { id: "approved", count: approved, label: "dpp.count.approved" as const },
    { id: "waiting", count: items.filter((i) => canApprove(i) && !isApproved(i)).length, label: "dpp.count.waiting" as const },
    { id: "incomplete", count: items.filter((i) => i.status === "incomplete").length, label: "dpp.count.incomplete" as const },
    { id: "conflict", count: items.filter((i) => i.status === "conflict").length, label: "dpp.count.conflict" as const },
    { id: "missing", count: items.filter((i) => i.status === "missing").length, label: "dpp.count.missing" as const },
  ];
  return (
    <div className="dpp__progress" role="status">
      <p><strong>{msg("dpp.progress", approved, items.length)}</strong></p>
      <div className="dpp__bar" aria-hidden="true">
        {segments.map((s) => s.count ? <span key={s.id} className={`dpp__seg dpp__seg--${s.id}`} style={{ flexGrow: s.count }} /> : null)}
      </div>
      <ul>
        {segments.map((s) => <li key={s.id}><span className={`dpp__key dpp__seg--${s.id}`} />{s.count} {msg(s.label)}</li>)}
      </ul>
    </div>
  );
}
