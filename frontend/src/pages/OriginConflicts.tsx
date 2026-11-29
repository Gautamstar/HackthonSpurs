import { t as msg } from "../i18n/messages";
import type { OriginConflict } from "../data/intake/originConflicts";
import { OriginCard } from "./OriginCard";
import "./HsCodes.css";

/** Components whose sources disagree about origin, open ones first. */
export function OriginConflicts({ conflicts, canEdit }: { conflicts: OriginConflict[]; canEdit: boolean }) {
  const sorted = [...conflicts].sort((a, b) => Number(a.status === "resolved") - Number(b.status === "resolved"));
  return (
    <section className="hs" aria-labelledby="origin-title">
      <h2 id="origin-title" className="visually-hidden">{msg("origin.tab")}</h2>
      <p className="muted small">{msg("origin.intro")}</p>
      {!sorted.length ? <p className="muted">{msg("origin.none")}</p> : null}
      <ul className="hs__list">
        {sorted.map((x) => (
          <OriginCard key={`${x.key}/${x.resolution?.at ?? ""}`} conflict={x} canEdit={canEdit} />
        ))}
      </ul>
    </section>
  );
}
