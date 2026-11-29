import { t as msg } from "../i18n/messages";
import { useState } from "react";
import { bucketOf, cad, pct, summarize } from "../data/evidence";
import { margin, minimumPrice, planned } from "../data/margin";
import { decimal } from "../i18n/number";
import type { BomLine, Costing } from "../data/types";
import { MarginNumber } from "./MarginNumber";
import { MarginRecords } from "./MarginRecords";
import "./Margin.css";

/** What a product earns per unit, and how a different purchase, rate or surtax would change that. */
export function Margin({ bom, costing }: { bom: BomLine[]; costing: Costing }) {
  const unproven = bom.filter((l) => bucketOf(l) === "unproven").sort((a, b) => b.costCad - a.costCad);
  const [swapId, setSwapId] = useState((unproven[0] ?? bom[0])?.componentId ?? "");
  const [swapCost, setSwapCost] = useState<number>();
  const [proves, setProves] = useState(false);
  const [rate, setRate] = useState<number>();
  const [surtax, setSurtax] = useState(false);
  const [target, setTarget] = useState<number>();

  const now = margin(bom, costing, planned(costing));
  const swap = swapCost === undefined ? undefined : { componentId: swapId, costCad: swapCost };
  const scenario = { rate: rate || costing.fx, surtax, swap };
  const next = margin(bom, costing, scenario);
  const changed = swap !== undefined || surtax || scenario.rate !== costing.fx;

  // A new purchase counts as unproven unless the person says it comes with proof.
  const share = (lines: BomLine[]) => {
    const { total, byBucket } = summarize(lines);
    return total ? byBucket.evidenced_cusma / total : 0;
  };
  const proofChange = swap !== undefined || proves;
  const nextBom = bom.map((l) => (l.componentId !== swapId || !proofChange ? l : {
    ...l, costCad: swap?.costCad ?? l.costCad,
    ...(proves ? { evidence: "supplier_origin_certification" as const, evidencedCountry: "CA" } : { evidence: "unknown_origin" as const, evidencedCountry: undefined }),
  }));
  const lowest = target === undefined ? undefined : minimumPrice(next.cost, target / 100, scenario.rate);

  const rows = [
    [msg("margin.revenue"), now.revenue, next.revenue],
    [msg("margin.material"), now.material, next.material],
    [msg("margin.surtax"), now.surtax, next.surtax],
    [msg("margin.conversion"), costing.conversionCad, costing.conversionCad],
    [msg("margin.cost"), now.cost, next.cost],
    [msg("margin.margin"), now.margin, next.margin],
  ] as const;

  return (
    <div className="margin">
      <p className="muted small">
        {msg("margin.intro", `${costing.currency} ${decimal(costing.price, 2)}`, decimal(costing.fx, 2), `${costing.source.file}, ${costing.source.where}`)}
      </p>

      <div className="margin__grid">
        <fieldset className="margin__what">
          <legend>{msg("margin.whatIf")}</legend>
          <label className="margin__field">
            {msg("margin.line")}
            <select value={swapId} onChange={(e) => setSwapId(e.target.value)}>
              {bom.map((l) => <option key={l.componentId} value={l.componentId}>{l.componentId}, {cad(l.costCad)}</option>)}
            </select>
          </label>
          <MarginNumber label={msg("margin.newCost")} initial="" onChange={setSwapCost} />
          <label className="margin__check">
            <input type="checkbox" checked={proves} onChange={(e) => setProves(e.target.checked)} />
            {msg("margin.proves")}
          </label>
          {costing.currency !== "CAD" ? (
            <MarginNumber label={msg("margin.rate", costing.currency)} initial={String(costing.fx)} onChange={setRate} />
          ) : null}
          {costing.surtaxes.length ? (
            <label className="margin__check">
              <input type="checkbox" checked={surtax} onChange={(e) => setSurtax(e.target.checked)} />
              {msg("margin.includeSurtax")}
            </label>
          ) : null}
        </fieldset>

        <div aria-live="polite">
          <div className="table-scroll">
            <table className="margin__table">
              <thead>
                <tr>
                  <th scope="col">{msg("margin.perUnit")}</th>
                  <th scope="col" className="num">{msg("margin.planned")}</th>
                  <th scope="col" className="num">{msg("margin.yours")}</th>
                </tr>
              </thead>
              <tbody>
                {rows.map(([label, a, b]) => (
                  <tr key={label}>
                    <th scope="row">{label}</th>
                    <td className="num">{cad(a)}</td>
                    <td className="num">{changed ? cad(b) : "–"}</td>
                  </tr>
                ))}
                <tr>
                  <th scope="row">{msg("margin.marginShare")}</th>
                  <td className="num">{pct(now.share)}</td>
                  <td className="num">{changed ? pct(next.share) : "–"}</td>
                </tr>
                <tr>
                  <th scope="row">{msg("margin.provenShare")}</th>
                  <td className="num">{pct(share(bom))}</td>
                  <td className="num">{proofChange ? pct(share(nextBom)) : "–"}</td>
                </tr>
              </tbody>
            </table>
          </div>
          <p className="muted small">{msg("margin.assumption")}</p>
        </div>
      </div>

      <section className="margin__charge">
        <h3>{msg("margin.minimumTitle")}</h3>
        <MarginNumber label={msg("margin.target")} initial="" onChange={setTarget} />
        <p aria-live="polite">
          {lowest === undefined ? msg("margin.targetNeeded")
            : msg("margin.minimum", `${costing.currency} ${decimal(lowest, 2)}`, cad(next.cost))}
        </p>
      </section>

      <MarginRecords bom={bom} costing={costing} />
    </div>
  );
}
