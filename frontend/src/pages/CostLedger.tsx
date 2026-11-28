import { decimal } from "../i18n/number";
import { t as msg, type MessageKey } from "../i18n/messages";
import type { BomLine, EvidenceType } from "../data/types";
import { EVIDENCE, bucketOf, cad, pct, summarize, type OriginBucket } from "../data/evidence";

const BUCKETS: { id: OriginBucket; label: MessageKey; tone: string }[] = [
  { id: "evidenced_cusma", label: "costLedger.provenInTheCUSMARegion", tone: "ok" },
  { id: "stated_outside", label: "costLedger.statedAsOutsideCUSMA", tone: "plain" },
  { id: "unproven", label: "costLedger.notProven", tone: "warn" },
];

/** Render nominal cost shares using the supplied bill of materials. */
export function CostLedger({ bom }: { bom: BomLine[] }) {
  const { total, byBucket, largestUnknown } = summarize(bom);
  // Cost per evidence type inside each bucket, for the ledger and the bar.
  const rows = BUCKETS.map((b) => {
    const byType = new Map<EvidenceType, number>();
    for (const l of bom) {
      if (bucketOf(l) === b.id) byType.set(l.evidence, (byType.get(l.evidence) ?? 0) + l.costCad);
    }
    const parts = [...byType.entries()].map(([type, amount]) => ({ type, amount })).sort((x, y) => y.amount - x.amount);
    return { ...b, label: msg(b.label), amount: byBucket[b.id], parts };
  });
  const barLabel = rows.map((r) => `${r.label} ${pct(r.amount / total)}`).join(", ");

  return (
    <section className="panel ledger" aria-labelledby="ledger-title">
      <h2 id="ledger-title">{msg("costLedger.costByEvidence")}</h2>
      <div className="mixbar" role="img" aria-label={msg("costLedger.shareOfMaterialCost", barLabel)}>
        {rows.flatMap((r) =>
          r.parts.map((p) => (
            <div
              key={`${r.id}-${p.type}`}
              style={{ flexGrow: p.amount, background: EVIDENCE[p.type].color }}
            />
          )),
        )}
      </div>
      <table className="sum">
        <thead className="visually-hidden">
          <tr>
            <th scope="col">{msg("costLedger.evidence")}</th>
            <th scope="col">{msg("costLedger.cADPerUnit")}</th>
            <th scope="col">{msg("costLedger.share")}</th>
          </tr>
        </thead>
        {rows.map((r) => (
          <tbody key={r.id} className={`sum__group sum__group--${r.tone}`}>
            <tr className="sum__bucket">
              <th scope="row">{r.label}</th>
              <td className="num">{decimal(r.amount, 2)}</td>
              <td className="num">{pct(r.amount / total)}</td>
            </tr>
            {r.parts.map((p) => (
              <tr key={p.type} className="sum__part">
                <th scope="row">
                  <span className="swatch" style={{ background: EVIDENCE[p.type].color }} aria-hidden="true" />
                  {msg(EVIDENCE[p.type].label)}
                </th>
                <td className="num">{decimal(p.amount, 2)}</td>
                <td />
              </tr>
            ))}
            {r.id === "unproven" && largestUnknown ? (
              <tr className="sum__note">
                <td colSpan={3}>
                  {msg("costLedger.largest")} <span className="mono">{largestUnknown.componentId}</span>,{" "}
                  {cad(largestUnknown.costCad)}
                </td>
              </tr>
            ) : null}
          </tbody>
        ))}
        <tfoot>
          <tr>
            <th scope="row">{msg("costLedger.total")}</th>
            <td className="num">{decimal(total, 2)}</td>
            <td className="num">100%</td>
          </tr>
        </tfoot>
      </table>
    </section>
  );
}
