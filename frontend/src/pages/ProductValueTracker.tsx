import { useCallback } from "react";
import { describeProblem } from "../api/client";
import { getTracker } from "../api/productTracker";
import { receiptHref } from "../data/receiptRoutes";
import { trackerHref, type TrackerAddress, type TrackerSelection as Selection } from "../data/trackerAddress";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { t } from "../i18n/messages";
import { TrackerCells } from "./TrackerCitations";
import { TrackerCoverage } from "./TrackerCoverage";
import { TrackerGaps, TrackerInputs } from "./TrackerInputs";
import { TrackerSelection } from "./TrackerSelection";
import { TrackerWebsite } from "./TrackerWebsite";
import "./PrivateProducts.css";
import "./ProductValueTracker.css";

/** Request the exact selection in the current address and show its scoped evidence or an explicit error. */
function TrackerResult({ bomReceiptId, costingReceiptId, productKey, revision, website }: Selection & { website?: { receipt: string; line: string } }) {
  const read = useCallback((signal: AbortSignal) =>
    getTracker({ bomReceiptId, costingReceiptId, productKey, revision }, signal),
  [bomReceiptId, costingReceiptId, productKey, revision]);
  const { state, reload } = usePrivateQuery(read);

  return <>
    <section className="panel private-proof">
      <h2>{t("tracker.scope")}: {productKey} · {revision}</h2>
      <nav className="receipt-review__links" aria-label={t("tracker.inputLinks")}>
        <a href={receiptHref("review", bomReceiptId)}>{t("tracker.reviewBom")}</a>
        {costingReceiptId && <a href={receiptHref("review", costingReceiptId)}>{t("tracker.reviewCosting")}</a>}
        <a href={trackerHref()}>{t("tracker.changeSelection")}</a>
      </nav>
      {state.kind === "loading" && <p role="status">{t("tracker.loading")}</p>}
      {state.kind === "error" && <p role="alert">{describeProblem(state.code)}</p>}
      {state.kind === "ready" && state.data.bomRevision && <>
        {state.data.bomRevision.drawingId && <p>{t("tracker.drawing", state.data.bomRevision.drawingId)}</p>}
        {state.data.bomRevision.status && <p>{t("tracker.sourceStatus", state.data.bomRevision.status)}</p>}
        <TrackerCells citation={state.data.bomRevision.source} label="tracker.scopeCitation" />
      </>}
      {state.kind !== "loading" && <button className="btn" type="button" onClick={reload}>{t("receiptReview.reloadLatest")}</button>}
    </section>
    {state.kind === "ready" && <>
      <TrackerCoverage result={state.data} />
      <TrackerWebsite scope={{ bomReceiptId, costingReceiptId, productKey, revision }} reference={website} />
      <TrackerGaps result={state.data} />
      <TrackerInputs lines={state.data.lines} />
    </>}
  </>;
}

/** Open the private value tracker with independent inventory and read-only result views. */
export function ProductValueTracker({ address }: { address: TrackerAddress }) {
  return <section className="private-proof value-tracker">
    <header>
      <nav className="receipt-review__links" aria-label={t("privateProduct.links")}>
        <a href="#/products">{t("privateProduct.title")}</a>
        <a href="#/review">{t("reviewQueue.reviewQueue")}</a>
      </nav>
      <h1>{t("tracker.title")}</h1>
      <p>{t("tracker.intro")}</p>
    </header>
    {address.kind === "result" ? <TrackerResult {...address.selection} website={address.website} /> : <>
      {address.kind === "invalid" && <p role="alert">{t("tracker.invalidAddress")}</p>}
      <TrackerSelection />
    </>}
  </section>;
}
