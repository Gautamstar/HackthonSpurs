import { useCallback, useState } from "react";
import { describeProblem } from "../api/client";
import { getProductLines, productLineHref } from "../api/productLines";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { trackerHref, type TrackerSelection } from "../data/trackerAddress";
import { t } from "../i18n/messages";
import { CreateProductBaseline } from "./CreateProductBaseline";
import { ReceiptPicker } from "./ReceiptPicker";
import "./PrivateProducts.css";

const pageSize = 25;

/** List private product lines independently of both synthetic fixture data and receipt-specific reviews. */
export function PrivateProductLines({ canManage, lastScope, directoryOnly = false }: { directoryOnly?: boolean; canManage: boolean; lastScope?: TrackerSelection }) {
  const [offset, setOffset] = useState(0);
  const [creating, setCreating] = useState(false);
  const read = useCallback((signal: AbortSignal) => getProductLines(offset, pageSize, signal), [offset]);
  const { state, reload } = usePrivateQuery(read);

  return <section className="private-proof">
    <header>
      <h1>{t("privateProduct.title")}</h1>
      <p>{t("privateProduct.intro")}</p>
      <nav className="receipt-review__links" aria-label={t("privateProduct.links")}>
        <a href="#/review">{t("reviewQueue.reviewQueue")}</a>
        <a href="#/products/demo">{t("tracker.openDemoProduct")}</a>
      </nav>
    </header>
    {!directoryOnly && <section className="panel private-proof">
      <h2>{t("tracker.title")}</h2>
      <p>{t("tracker.intro")}</p>
      <a className="btn btn--primary" href={trackerHref(lastScope)}>{lastScope ? t("hybrid.resume", lastScope.productKey, lastScope.revision) : t("tracker.open")}</a>
      {lastScope && <a href={trackerHref()}>{t("tracker.changeSelection")}</a>}
    </section>}
    {canManage && !creating && <button className={directoryOnly ? "btn btn--primary" : "btn"} type="button" onClick={() => setCreating(true)}>
      {t("privateProduct.createBaseline")}
    </button>}
    {canManage && creating && <CreateProductBaseline onClose={() => setCreating(false)} />}
    {state.kind === "loading" && <p role="status">{t("privateProduct.loading")}</p>}
    {state.kind === "error" && <>
      <p role="alert">{describeProblem(state.code)}</p>
      <button type="button" className="btn" onClick={reload}>{t("receiptReview.reloadList")}</button>
    </>}
    {state.kind === "ready" && (state.data.length ? <ul className="private-proof__list">
      {state.data.map(({ id, identity, basis }) => <li className="panel" key={id}>
        <a data-product-line-id={id} className="private-proof__item" href={productLineHref(id)}>
          <strong>{identity.productId} · {identity.lineId} · {identity.partId}</strong>
          <small>{t(`privateProduct.basis.${basis}`)}</small>
        </a>
      </li>)}
    </ul> : <p>{t("privateProduct.empty")}</p>)}
    {(offset > 0 || state.kind === "ready" && state.data.length === pageSize) && <div className="private-proof__controls">
      <button type="button" className="btn" disabled={offset === 0}
        onClick={() => setOffset((current) => current - pageSize)}>{t("documentInventory.previous")}</button>
      <button type="button" className="btn" disabled={state.kind !== "ready" || state.data.length !== pageSize}
        onClick={() => setOffset((current) => current + pageSize)}>{t("documentInventory.next")}</button>
    </div>}
    <details className="panel">
      <summary>{t("receiptReview.tracker")}</summary>
      <ReceiptPicker screen="products" />
    </details>
  </section>;
}
