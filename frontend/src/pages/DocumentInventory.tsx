import { useCallback, useEffect, useId, useState } from "react";
import { describeProblem } from "../api/client";
import { getDocumentInventory, type DocumentInventoryItem, type DocumentInventoryPage } from "../api/documentInventory";
import { FailureReason } from "../components/FailureReason";
import { readingHref, receiptHref } from "../data/receiptRoutes";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { getLanguage } from "../i18n/locale";
import { t } from "../i18n/messages";
import { ReceiptPending } from "./ReceiptPending";
import "./PrivateProducts.css";

const workbook = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

/** Display only the receipt metadata provided by the server, without reading its contents. */
export function InventorySummary({ item }: { item: DocumentInventoryItem }) {
  const formatted = new Intl.DateTimeFormat(getLanguage(), { dateStyle: "medium", timeStyle: "short" })
    .format(new Date(item.createdAt));
  return <>
    <strong>{item.mediaType === workbook ? "XLSX" : item.mediaType === "application/pdf" ? "PDF" : item.mediaType === "text/csv" ? "CSV" : item.mediaType}</strong>
    <small><time dateTime={item.createdAt}>{formatted}</time> · {
      t(item.sendToOcr ? "documentInventory.ocr" : "documentInventory.local")
    } · {t(`receipt.state${item.state}`)}</small>
  </>;
}

const FIRST_DELAY = 2_000;
const MAX_DELAY = 10_000;
/** Stop after about ten minutes, so a receipt no worker will pick up does not poll forever. */
const MAX_CHECKS = 70;

/**
 * Keep the shown page current while any receipt on it is still queued or processing. Fresh rows
 * replace the page quietly, without the loading state a manual refresh shows. Checks start at 2 s,
 * back off to 10 s and pause while the tab is hidden.
 */
function useLiveInventory(loaded: DocumentInventoryPage | undefined, cursor: string | undefined) {
  const [live, setLive] = useState<{ base: DocumentInventoryPage; data: DocumentInventoryPage }>();
  const page = live && live.base === loaded ? live.data : loaded;
  const pending = !!page?.items.some((i) => i.state === "Queued" || i.state === "Processing");

  useEffect(() => {
    if (!pending || !loaded) return;
    const controller = new AbortController();
    let delay = FIRST_DELAY;
    let checks = 0;
    let timer = 0;
    const schedule = () => {
      if (controller.signal.aborted || ++checks > MAX_CHECKS) return;
      timer = window.setTimeout(() => {
        if (document.hidden) { schedule(); return; }
        void getDocumentInventory(cursor, controller.signal).then((data) => {
          setLive({ base: loaded, data });
          delay = Math.min(delay * 1.5, MAX_DELAY);
        }).catch(() => { delay = MAX_DELAY; }).finally(schedule);
      }, delay);
    };
    schedule();
    return () => { controller.abort(); window.clearTimeout(timer); };
  }, [pending, loaded, cursor]);

  return page;
}

/** Let a verified workspace account open or select a receipt without knowing its identifier. */
export function DocumentInventory({ screen, onSelect, inspect, saved }: {
  screen: "documents" | "review" | "workbook" | "source";
  onSelect?: (item: DocumentInventoryItem) => void;
  inspect?: boolean;
  /** This browser's list of receipts that feed Open problems, with ways to change it. */
  saved?: { ids: string[]; add: (id: string) => void; remove: (id: string) => void };
}) {
  const title = useId();
  const [cursors, setCursors] = useState<(string | undefined)[]>([undefined]);
  const cursor = cursors[cursors.length - 1];
  const read = useCallback((signal: AbortSignal) => getDocumentInventory(cursor, signal), [cursor]);
  const { state, reload } = usePrivateQuery(read);
  const loaded = state.kind === "ready" ? state.data : undefined;
  const page = useLiveInventory(loaded, cursor);
  const next = page?.nextCursor;
  const hasPrevious = cursors.length > 1;
  const items = (page?.items ?? []).filter((item) => screen !== "workbook" || item.mediaType === workbook && !item.sendToOcr);

  const completed = screen === "documents" ? items.find(i => i.state === "Completed") : undefined;
  return <section className="panel private-proof" aria-labelledby={title}>
    <h2 id={title}>{t("documentInventory.title")}</h2>
    {completed && <ReceiptPending item={completed} />}
    {state.kind === "loading" && <p role="status">{t("documentInventory.loading")}</p>}
    {state.kind === "error" && <>
      <p role="alert">{describeProblem(state.code)}</p>
      <button className="btn" type="button" onClick={reload}>{t("documentInventory.refresh")}</button>
    </>}
    {page && !items.length && <p>{t("documentInventory.emptyPage")}</p>}
    {items.length > 0 && <ul className="private-proof__list">{items.map((item) => <li key={item.id}>
      {onSelect
        ? <button className="btn private-proof__item" type="button" disabled={item.state !== "Completed"}
          title={item.id} data-receipt-id={item.id} onClick={() => onSelect(item)}><InventorySummary item={item} /></button>
        : <a className="private-proof__item" title={item.id} data-receipt-id={item.id}
          href={screen === "review" ? receiptHref("review", item.id) : readingHref(item.id)}>
          <InventorySummary item={item} />
        </a>}
      {screen === "documents" && item.state === "Completed" && <a href={receiptHref("review", item.id)}>{t("receiptReview.openReview")}</a>}
      {item.state === "Failed" && <FailureReason id={item.id} />}
      {saved && item.state === "Completed" && <SavedToggle id={item.id} saved={saved} />}
      <details><summary>{t("hybrid.receiptId")}</summary><small className="mono">{item.id}</small></details>
      {inspect && item.state === "Completed" && <a className="tracker-inventory-link"
        href={readingHref(item.id)} target="_blank" rel="noreferrer">{t("tracker.inspectReceipt")}</a>}
    </li>)}</ul>}
    {(hasPrevious || next) && <div className="private-proof__controls">
      <button className="btn" type="button" disabled={!hasPrevious}
        onClick={() => setCursors((previous) => previous.slice(0, -1))}>{t("documentInventory.previous")}</button>
      <button className="btn" type="button" disabled={!next} onClick={() => {
        if (next) setCursors((previous) => [...previous, next]);
      }}>{t("documentInventory.next")}</button>
    </div>}
  </section>;
}

/** Add a completed receipt to this browser's checks, or take it out. Nothing changes on the server. */
function SavedToggle({ id, saved }: { id: string; saved: { ids: string[]; add: (id: string) => void; remove: (id: string) => void } }) {
  const on = saved.ids.includes(id.toLowerCase());
  return (
    <button type="button" className="btn btn--sm btn--ghost inventory__saved" aria-pressed={on}
      title={t(on ? "links.forgetHint" : "links.addHint")} onClick={() => (on ? saved.remove(id) : saved.add(id))}>
      {t(on ? "links.forget" : "links.add")}
    </button>
  );
}
