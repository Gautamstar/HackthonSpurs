import { useCallback, useId, useState } from "react";
import { describeProblem } from "../api/client";
import { getDocumentInventory, type DocumentInventoryItem } from "../api/documentInventory";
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

/** Let a verified workspace account open or select a receipt without knowing its identifier. */
export function DocumentInventory({ screen, onSelect, inspect }: {
  screen: "documents" | "review" | "workbook" | "source";
  onSelect?: (item: DocumentInventoryItem) => void;
  inspect?: boolean;
}) {
  const title = useId();
  const [cursors, setCursors] = useState<(string | undefined)[]>([undefined]);
  const cursor = cursors[cursors.length - 1];
  const read = useCallback((signal: AbortSignal) => getDocumentInventory(cursor, signal), [cursor]);
  const { state, reload } = usePrivateQuery(read);
  const page = state.kind === "ready" ? state.data : undefined;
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
