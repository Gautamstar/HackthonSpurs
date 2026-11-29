import type { Lot } from "../data/dpp/model";
import { t as msg } from "../i18n/messages";

/** One line describing a lot, so a person can tell the choices apart. */
function describe(lot: Lot) {
  const facts = [
    lot.received[0]?.value && msg("dpp.received", lot.received[0].value),
    lot.recycled[0] && msg("dpp.recycledShort", lot.recycled[0].value),
    lot.carbon[0]?.value,
    lot.cast[0] && `${msg("dpp.castIn")} ${lot.cast[0].value}`,
  ].filter(Boolean);
  return [msg("dpp.lotName", lot.id), ...facts].join(", ");
}

/** Which material lot went into the goods. Documents cannot say this, so a person chooses. */
export function DppLots({ lots, chosen, pick }: {
  lots: Lot[]; chosen: Record<string, string>; pick: (part: string, lot: string) => void;
}) {
  const parts = [...new Set(lots.flatMap((l) => l.parts))].sort();
  if (!parts.length) return null;
  return (
    <section className="panel dpp__lots" aria-labelledby="dpp-lots-title">
      <h2 id="dpp-lots-title">{msg("dpp.lotsTitle")}</h2>
      <p className="muted small">{msg("dpp.lotsNote")}</p>
      {parts.map((part) => (
        <label key={part} className="dpp__lot">
          <span className="mono">{part}</span>
          <select value={chosen[part] ?? ""} onChange={(e) => pick(part, e.target.value)}>
            <option value="">{msg("dpp.notChosen")}</option>
            {lots.filter((l) => l.parts.includes(part)).map((l) => <option key={l.id} value={l.id}>{describe(l)}</option>)}
          </select>
        </label>
      ))}
    </section>
  );
}
