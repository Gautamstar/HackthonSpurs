import { decimal } from "../i18n/number";
import { t as msg } from "../i18n/messages";
import type { BomLine, SourceRef } from "../data/types";
import { Cite, Stamp } from "./Cite";
import { sourceHref } from "../data/sourceHref";

interface BomTableProps {
  bom: BomLine[];
  total: number;
  numberOf: (s: SourceRef) => number;
  onOpenSource: (n: number) => void;
}

/** Render the BOM and total with citation numbers supplied by the lookup and a callback to open a selected source. */
export function BomTable({ bom, total, numberOf, onOpenSource }: BomTableProps) {
  return (
    <section className="pe__bom" aria-labelledby="bom-title">
      <h2 id="bom-title" className="visually-hidden">{msg("bomTable.billOfMaterials")}</h2>
      <div className="table-scroll">
        <table className="bom">
          <thead>
            <tr>
              <th scope="col">{msg("bomTable.component")}</th>
              <th scope="col">{msg("bomTable.supplier")}</th>
              <th scope="col">{msg("bomTable.bOMSays")}</th>
              <th scope="col">{msg("bomTable.evidenceOnFile")}</th>
              <th scope="col" className="num">
                {msg("bomTable.cADUnit")}
              </th>
              <th scope="col" className="num">
                {msg("bomTable.source")}
              </th>
            </tr>
          </thead>
          <tbody>
            {bom.map((l) => (
              <tr key={l.componentId}>
                <td>
                  <div className="strong-500">{l.description}</div>
                  <div className="bom__codes">
                    <span className="mono">{l.componentId}</span>
                    <span>
                      {msg("bomTable.hS")} <span className="mono">{l.suggestedHs}</span> <em>{msg(l.hsConfirmed ? "hs.confirmedShort" : "bomTable.suggested")}</em>
                    </span>
                  </div>
                </td>
                <td data-label={msg("bomTable.supplier")}>{l.supplier}</td>
                <td
                  data-label={msg("bomTable.bOMSays")}
                  className={l.originPerBom.toLowerCase() === "unknown" ? "bom__unknown" : undefined}
                >
                  {l.originPerBom}
                </td>
                <td>
                  <Stamp type={l.evidence} country={l.evidencedCountry} />
                  <div className="note">{l.note}</div>
                </td>
                <td className="num">{decimal(l.costCad, 2)}</td>
                <td className="num">
                  <Cite n={numberOf(l.source)} source={l.source} onOpen={onOpenSource} />
                </td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr>
              <th scope="row" colSpan={4}>
                {msg("bomTable.totalStandardMaterialCost")}
              </th>
              <td className="num">{decimal(total, 2)}</td>
              <td />
            </tr>
          </tfoot>
        </table>
      </div>
    </section>
  );
}

/** Render the given cited sources in reference order. */
export function SourcesList({ sources }: { sources: SourceRef[] }) {
  return (
    <section className="sources" aria-labelledby="src-title">
      <h2 id="src-title" className="visually-hidden">{msg("bomTable.sources")}</h2>
      <ol className="sources__list">
        {sources.map((s, i) => (
          <li key={i} id={`src-${i + 1}`} tabIndex={-1}>
            <span className="sources__n">{i + 1}</span>
            {/* Uploads open their receipt. Demo records open the review view. */}
            <a href={sourceHref(s)} className="mono">
              {s.file}
            </a>
            <span className="muted">{s.where}</span>
          </li>
        ))}
      </ol>
    </section>
  );
}
