import { t as msg } from "../i18n/messages";
import type { HsItem } from "../data/intake/hsCodes";
import { HsCard } from "./HsCard";
import "./HsCodes.css";

/** Tariff codes for the product and its components, with disagreements first. */
export function HsCodes({ items, canEdit }: { items: HsItem[]; canEdit: boolean }) {
  return (
    <section className="hs" aria-labelledby="hs-title">
      <h2 id="hs-title" className="visually-hidden">{msg("hs.tab")}</h2>
      <p className="muted small">{msg("hs.intro")}</p>
      <ul className="hs__list">
        {items.map((item) => (
          <HsCard key={`${item.key}/${item.resolution?.at ?? ""}`} item={item} canEdit={canEdit} />
        ))}
      </ul>
    </section>
  );
}
