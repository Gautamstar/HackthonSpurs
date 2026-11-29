import { t as msg, type MessageKey } from "../i18n/messages";
import { cad, pct } from "../data/evidence";
import { sourceHref } from "../data/sourceHref";
import { lineCost, planned } from "../data/margin";
import { decimal } from "../i18n/number";
import type { BomLine, Costing, PriceRecord, SourceRef } from "../data/types";

const KIND: Record<PriceRecord["kind"], MessageKey> = {
  list: "margin.kindList", quote: "margin.kindQuote", order: "margin.kindOrder", invoice: "margin.kindInvoice",
};

/** Cite a document, linking to it when it is an upload. */
function Source({ source }: { source: SourceRef }) {
  const text = `${source.file}, ${source.where}`;
  return source.documentId ? <a href={sourceHref(source)}>{text}</a> : <span>{text}</span>;
}

/** Compare the selling prices on record, and show what a surtax adds to purchased lines. */
export function MarginRecords({ bom, costing }: { bom: BomLine[]; costing: Costing }) {
  const money = (n: number) => `${costing.currency} ${decimal(n, 2)}`;
  const base = { ...planned(costing), surtax: true };
  return (
    <>
      <h3>{msg("margin.priceTitle")}</h3>
      <div className="table-scroll">
        <table className="margin__table">
          <thead>
            <tr>
              <th scope="col">{msg("margin.document")}</th>
              <th scope="col" className="num">{msg("margin.unitPrice")}</th>
              <th scope="col">{msg("margin.againstRecord", money(costing.price))}</th>
              <th scope="col">{msg("margin.source")}</th>
            </tr>
          </thead>
          <tbody>
            {costing.prices.map((p) => {
              const diff = p.price - costing.price;
              const same = Math.abs(diff) < 0.005;
              return (
                <tr key={`${p.kind}|${p.source.file}`}>
                  <td>{msg(KIND[p.kind])}</td>
                  <td className="num">{money(p.price)}</td>
                  <td className={same ? undefined : "margin__bad"}>
                    {same ? msg("margin.matches") : msg("margin.differs", `${diff > 0 ? "+" : "−"}${money(Math.abs(diff))}`)}
                  </td>
                  <td><Source source={p.source} /></td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      {costing.surtaxes.map((x) => {
        const line = bom.find((l) => l.componentId === x.componentId);
        if (!line) return null;
        const cost = lineCost(line, costing, base);
        return (
          <section key={x.componentId} className="margin__charge">
            <h3>{msg("margin.landedTitle", x.componentId)}</h3>
            <p>{msg("margin.landed", line.description, cad(cost.base), pct(x.rate), cad(cost.base + cost.surtax), x.from)}</p>
            <p className="muted small">{msg("margin.source")}: <Source source={x.source} /></p>
            {x.remission ? <p className="muted small">{msg("margin.remission")} <Source source={x.remission} /></p> : null}
          </section>
        );
      })}
      {costing.surtaxes.length ? <p className="muted small">{msg("margin.landedLimits")}</p> : null}
    </>
  );
}
