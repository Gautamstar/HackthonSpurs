import { useCallback, useState, type FormEvent } from "react";
import { describeProblem } from "../api/client";
import type { DocumentInventoryItem } from "../api/documentInventory";
import { getTrackerScopes } from "../api/productTracker";
import { readingHref, receiptHref } from "../data/receiptRoutes";
import { trackerHref } from "../data/trackerAddress";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { t } from "../i18n/messages";
import { DocumentInventory, InventorySummary } from "./DocumentInventory";

type SourceRole = "bom" | "costing";

/** Pick a completed workbook from server inventory; keep optional costing separate from material value. */
function PickWorkbook({ role, item, onChange }: {
  role: SourceRole; item?: DocumentInventoryItem; onChange: (item?: DocumentInventoryItem) => void;
}) {
  const [open, setOpen] = useState(role === "bom");
  return <section className="panel private-proof">
    <h2>{t(`tracker.source.${role}`)}</h2>
    {item ? <>
      <p className="private-proof__item"><InventorySummary item={item} /></p>
      <div className="private-proof__controls">
        <button className="btn" type="button" onClick={() => { onChange(); setOpen(true); }}>{t("tracker.changeSource")}</button>
        {role === "costing" && <button className="btn" type="button" onClick={() => { onChange(); setOpen(false); }}>
          {t("tracker.withoutCosting")}</button>}
      </div>
    </> : <>
      <p>{t(role === "bom" ? "tracker.bomHelp" : "tracker.costingHelp")}</p>
      {open ?
        <DocumentInventory screen="workbook" inspect onSelect={onChange} /> :
        <button className="btn" type="button" onClick={() => setOpen(true)}>{t("tracker.addCosting")}</button>}
    </>}
  </section>;
}

/** Select the exact product/revision from the BOM and navigate to its reproducible result. */
function ChooseScope({ bom, costing }: { bom: string; costing?: string }) {
  const [index, setIndex] = useState("");
  const read = useCallback((signal: AbortSignal) => getTrackerScopes(bom, signal), [bom]);
  const { state, reload } = usePrivateQuery(read);
  const scopes = state.kind === "ready" ? state.data.scopes : [];
  const selected = scopes.length === 1 ? "0" : index;

  /** Commit the chosen identifiers to the hash instead of saving inputs in browser storage. */
  function open(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const scope = selected ? scopes[Number(selected)] : undefined;
    if (scope) window.location.hash = trackerHref({
      bomReceiptId: bom, costingReceiptId: costing, productKey: scope.productKey, revision: scope.revision,
    });
  }

  return <section className="panel private-proof">
    <h2>{t("tracker.scope")}</h2>
    {state.kind === "loading" && <p role="status">{t("tracker.loadingScopes")}</p>}
    {state.kind === "error" && <>
      <p role="alert">{describeProblem(state.code)}</p>
      <button className="btn" type="button" onClick={reload}>{t("receiptReview.reloadList")}</button>
    </>}
    {state.kind === "ready" && !scopes.length && <>
      <p>{t("tracker.noScopes")}</p>
      <nav className="receipt-review__links" aria-label={t("privateProduct.links")}>
        <a href={readingHref(bom)}>{t("intake.openReceipt")}</a>
        <a href={receiptHref("review", bom)}>{t("receiptReview.openReview")}</a>
      </nav>
    </>}
    {scopes.length > 0 && <form className="private-proof__form" onSubmit={open}>
      <fieldset>
        <label>{t("tracker.productRevision")}
          <select required value={selected} onChange={(event) => setIndex(event.target.value)}>
            <option value="">{t("tracker.chooseScope")}</option>
            {scopes.map(({ productKey, revision, drawingId }, i) =>
              <option key={i} value={i}>{productKey} · {revision}{drawingId && ` · ${drawingId}`}</option>)}
          </select>
        </label>
        <button className="btn btn--primary" type="submit" disabled={!selected}>{t("tracker.run")}</button>
      </fieldset>
    </form>}
  </section>;
}

/** Begin with inventory rather than browser bookmarks and ask for scope only after choosing a BOM. */
export function TrackerSelection() {
  const [bom, setBom] = useState<DocumentInventoryItem>();
  const [costing, setCosting] = useState<DocumentInventoryItem>();
  return <>
    <PickWorkbook role="bom" item={bom} onChange={setBom} />
    {bom && <>
      <PickWorkbook role="costing" item={costing} onChange={setCosting} />
      <ChooseScope key={bom.id} bom={bom.id} costing={costing?.id} />
    </>}
  </>;
}
