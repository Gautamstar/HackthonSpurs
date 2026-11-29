import { useState } from "react";
import { useDpp } from "../data/dpp/useDpp";
import { t as msg } from "../i18n/messages";
import { DppBuyer } from "./DppBuyer";
import { DppDraft } from "./DppDraft";
import { DppItems } from "./DppItems";
import { DppLots } from "./DppLots";
import { DppProgress } from "./DppProgress";
import { ScanStatus } from "./ScanStatus";
import "./Dpp.css";

/** A product passport built from the receipts remembered in this browser, answered item by item. */
export function Dpp({ receipts }: { receipts: string[] }) {
  const dpp = useDpp(receipts);
  const [buyer, setBuyer] = useState(false);
  const { product, built } = dpp;
  return (
    <>
      <ScanStatus scan={dpp} />
      {!product || !built ? (dpp.total ? <p className="muted">{msg("dpp.noProduct")}</p> : null) : (
        <>
          <div className="dpp__bar-top">
            <label>
              <span>{msg("dpp.product")}</span>
              <select value={product.id} onChange={(e) => dpp.pickProduct(e.target.value)}>
                {dpp.products.map((p) => <option key={p.id} value={p.id}>{p.id}</option>)}
              </select>
            </label>
            <div className="dpp__views" role="group" aria-label={msg("dpp.view")}>
              <button type="button" aria-pressed={!buyer} onClick={() => setBuyer(false)}>{msg("dpp.prepare")}</button>
              <button type="button" aria-pressed={buyer} onClick={() => setBuyer(true)}>{msg("dpp.buyerView")}</button>
            </div>
          </div>
          {buyer ? <DppBuyer productId={product.id} items={built.items} isApproved={dpp.isApproved} /> : (
            <>
              <DppProgress items={built.items} isApproved={dpp.isApproved} />
              <DppDraft problems={built.draft} />
              <DppLots lots={built.lots} chosen={dpp.chosen} pick={dpp.pickLot} />
              <p className="muted small">{msg("dpp.approvalNote")}</p>
              <DppItems items={built.items} isApproved={dpp.isApproved} approve={dpp.approve} />
            </>
          )}
        </>
      )}
    </>
  );
}
