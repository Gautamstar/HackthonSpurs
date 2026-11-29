import { useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";
import { describeProblem } from "../api/client";
import { getTracker, type TrackerResult as Result } from "../api/productTracker";
import { receiptHref } from "../data/receiptRoutes";
import { trackerHref, type TrackerAddress, type TrackerContext, type TrackerSelection as Selection } from "../data/trackerAddress";
import { requestedTrackerFocus } from "../data/trackerNavigation";
import { highestComparableGap, trackerLauncher } from "../data/trackerPresentation";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { t } from "../i18n/messages";
import { TrackerCells } from "./TrackerCitations";
import { TrackerCoverage } from "./TrackerCoverage";
import { TrackerGaps, TrackerPriority } from "./TrackerGaps";
import { TrackerInputs } from "./TrackerInputs";
import { TrackerSelection } from "./TrackerSelection";
import { TrackerWebsite } from "./TrackerWebsite";
import "./PrivateProducts.css";
import "./ProductValueTracker.css";

const originBoundaryId = "tracker-origin-boundary";

/** Reject a mismatched payload before rendering amounts, rows or any partial details for a different scope. */
function sameSelection(ready: Result, { bomReceiptId, costingReceiptId, productKey, revision }: Selection) {
  return ready.productKey === productKey && ready.revision === revision &&
    Array.isArray(ready.lines) && typeof ready.bomReceiptId === "string" &&
    ready.bomReceiptId.toLowerCase() === bomReceiptId.toLowerCase() &&
    (typeof ready.costingReceiptId === "string" ? ready.costingReceiptId.toLowerCase() : "") === (costingReceiptId ?? "").toLowerCase();
}

/** Request the exact selection in the current address and show its scoped evidence or an explicit error. */
function TrackerResult({ selection, website, onScope }: TrackerContext & { onScope: (scope: Selection) => void }) {
  const { bomReceiptId, costingReceiptId, productKey, revision } = selection;
  const context = { selection, website };
  const read = useCallback((signal: AbortSignal) =>
    getTracker({ bomReceiptId, costingReceiptId, productKey, revision }, signal),
  [bomReceiptId, costingReceiptId, productKey, revision]);
  const { state, reload } = usePrivateQuery(read);
  const [detail, setDetail] = useState<{ index: number }>();
  const [focus] = useState(() => requestedTrackerFocus(context, window.location.hash.split("?")[1]));
  const heading = useRef<HTMLHeadingElement>(null);
  const restored = useRef(false);
  const ready = state.kind === "ready" && sameSelection(state.data, selection) ? state.data : undefined;
  const wrongScope = state.kind === "ready" && !ready;
  const launcher = ready && focus ? trackerLauncher(ready, focus) : undefined;
  const priority = ready ? highestComparableGap(ready) : undefined;

  useEffect(() => {
    if (ready) onScope({ bomReceiptId, costingReceiptId, productKey, revision });
  }, [ready, onScope, bomReceiptId, costingReceiptId, productKey, revision]);

  useLayoutEffect(() => {
    if (!focus || restored.current || state.kind === "loading") return;
    restored.current = true;
    (launcher ? document.getElementById(launcher) ?? heading.current : heading.current)?.focus();
  }, [focus, launcher, state.kind]);

  useLayoutEffect(() => {
    if (detail) document.getElementById("tracker-details-heading-" + detail.index)?.focus();
  }, [detail]);

  /** Reveal and focus the requested row details without replacing the scoped tracker route. */
  function inspect(index: number) {
    setDetail({ index });
  }

  /** Drop transient disclosure state before requesting a fresh physical input list. */
  function refresh() {
    setDetail(undefined);
    reload();
  }

  return <>
    <section className="panel private-proof tracker-scope">
      <h2 ref={heading} tabIndex={-1}>{productKey} · {t("hybrid.revision", revision)}</h2>
      {focus && ready && !launcher && <p role="status">{t("tracker.launcherUnavailable")}</p>}
      {ready && priority !== undefined && <TrackerPriority result={ready} index={priority} context={context}
        inspect={() => inspect(priority)} expanded={detail?.index === priority} describedBy={originBoundaryId} />}
      <details><summary>{t("tracker.scope")}</summary>
        <nav className="receipt-review__links" aria-label={t("tracker.inputLinks")}>
          <a href={receiptHref("review", bomReceiptId)}>{t("tracker.reviewBom")}</a>
          {costingReceiptId && <a href={receiptHref("review", costingReceiptId)}>{t("tracker.reviewCosting")}</a>}
          <a href={trackerHref()}>{t("tracker.changeSelection")}</a>
        </nav>
        {ready && <button className="btn" type="button" onClick={refresh}>{t("receiptReview.reloadLatest")}</button>}
      </details>
      {state.kind === "loading" && <p role="status">{t("tracker.loading")}</p>}
      {state.kind === "error" && <p role="alert">{describeProblem(state.code)}</p>}
      {wrongScope && <p role="alert">{t("tracker.scopeMismatch")}</p>}
      {ready?.bomRevision && <details><summary>{t("tracker.scopeCitation")}</summary>
        {ready.bomRevision.drawingId && <p>{t("tracker.drawing", ready.bomRevision.drawingId)}</p>}
        {ready.bomRevision.status && <p>{t("tracker.sourceStatus", ready.bomRevision.status)}</p>}
        <TrackerCells citation={ready.bomRevision.source} label="tracker.scopeCitation" />
      </details>}
      {(state.kind === "error" || wrongScope) && <button className="btn" type="button" onClick={refresh}>{t("receiptReview.reloadLatest")}</button>}
    </section>
    {ready && <>
      <TrackerCoverage result={ready} />
      <TrackerGaps result={ready} hasPriority={priority !== undefined} />
      <TrackerInputs lines={ready.lines} context={context} openIndex={detail?.index} inspect={inspect} close={() => setDetail(undefined)} />
      <TrackerWebsite scope={selection} reference={website} />
    </>}
  </>;
}

/** Open the private value tracker with independent inventory and read-only result views. */
export function ProductValueTracker({ address, onScope }: { address: TrackerAddress; onScope: (scope: Selection) => void }) {
  return <section className="private-proof value-tracker">
    <header className={address.kind === "result" ? "tracker-result-header" : undefined}>
      <nav className="receipt-review__links" aria-label={t("privateProduct.links")}>
        <a href="#/products">{t("privateProduct.title")}</a>
        <a href="#/review">{t("reviewQueue.reviewQueue")}</a>
      </nav>
      <h1>{t("tracker.title")}</h1>
      {address.kind === "result" ? <p id={originBoundaryId} className="tracker-origin-boundary">{t("tracker.originBoundary")}</p>
        : <p>{t("tracker.intro")}</p>}
    </header>
    {address.kind === "result" ? <TrackerResult key={window.location.hash} onScope={onScope} {...address} /> : <>
      {address.kind === "invalid" && <p role="alert">{t("tracker.invalidAddress")}</p>}
      <TrackerSelection />
    </>}
  </section>;
}
