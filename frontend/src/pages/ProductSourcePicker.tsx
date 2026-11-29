import { useCallback, useState } from "react";
import { describeProblem } from "../api/client";
import type { DocumentInventoryItem } from "../api/documentInventory";
import type { ProductSource } from "../api/productLines";
import { getReceiptReviewSet } from "../api/reviews";
import { groupProductRows, type ReviewedProductRow } from "../data/productRows";
import { receiptHref } from "../data/receiptRoutes";
import { reviewedValue } from "../data/reviews";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { t } from "../i18n/messages";
import { DocumentInventory, InventorySummary } from "./DocumentInventory";
import { CitationLink } from "./ReceiptSource";

/** Format the exact row coordinate, including the OCR fragment and header when applicable. */
function rowLabel({ coordinate: at }: ReviewedProductRow) {
  return at.kind === "cells" ? t("privateProduct.sheetRow", at.sheet, at.row, at.headerRow, at.firstColumn)
    : t(at.geometry ? "privateProduct.visualRow" : "privateProduct.ocrRow", at.page, at.fragment, at.header, at.row);
}

/** Present current approved rows for one receipt and allow choosing one, never merging across rows. */
function ReviewedRows({ receipt, workbookOnly, select }: {
  receipt: string; workbookOnly: boolean; select: (row: ReviewedProductRow) => void;
}) {
  const read = useCallback((signal: AbortSignal) => getReceiptReviewSet(receipt, signal), [receipt]);
  const { state, reload } = usePrivateQuery(read);
  const rows = state.kind === "ready" ? groupProductRows(receipt, state.data.items, workbookOnly) : [];

  return <>
    <a href={receiptHref("review", receipt)}>{t("receiptReview.openReview")}</a>
    {state.kind === "loading" && <p role="status">{t("receiptReview.loading")}</p>}
    {state.kind === "error" && <>
      <p role="alert">{describeProblem(state.code)}</p>
      <button type="button" className="btn" onClick={reload}>{t("receiptReview.reloadList")}</button>
    </>}
    {state.kind === "ready" && state.data.extensionOmitted && <p role="status">{t("receiptReview.extensionOmitted")}</p>}
    {state.kind === "ready" && (rows.length ? <ul className="private-proof__list">
      {rows.map((row) => <li key={row.key}>
        <details>
          <summary>{rowLabel(row)}</summary>
          <ul>{row.fields.map((field) => <li key={field.assertionId}>
            {t(`receiptReview.field.${field.source.field}`)}: {reviewedValue(field)?.value} {reviewedValue(field)?.unit}
            {field.source.evidence[0] && <> · <CitationLink receipt={receipt} evidence={field.source.evidence[0]} /></>}
          </li>)}</ul>
        </details>
        <button type="button" className="btn" data-source-row={row.coordinate.row}
          onClick={() => select(row)}>{t("privateProduct.useRow", rowLabel(row))}</button>
      </li>)}
    </ul> : <p>{t("privateProduct.noReviewedRows")}</p>)}
  </>;
}

/** Pick a receipt through the inventory and choose one row whose assertion heads were persisted. */
export function ProductSourcePicker({ workbookOnly, onSource }: {
  workbookOnly: boolean; onSource: (source?: ProductSource) => void;
}) {
  const [receipt, setReceipt] = useState<DocumentInventoryItem>();
  const [selected, setSelected] = useState<ReviewedProductRow>();

  /** Clear the previous row and open the supplied receipt or return to inventory. */
  function switchReceipt(next?: DocumentInventoryItem) {
    setReceipt(next);
    setSelected(undefined);
    onSource(undefined);
  }

  return <div className="private-proof__picker">
    <p>{t(workbookOnly ? "privateProduct.chooseWorkbook" : "privateProduct.chooseSource")}</p>
    {!receipt ? <DocumentInventory screen={workbookOnly ? "workbook" : "source"} onSelect={switchReceipt} /> : <>
      <p className="private-proof__item"><InventorySummary item={receipt} /></p>
      <button type="button" className="btn" onClick={() => switchReceipt()}>{t("receiptReview.anotherReceipt")}</button>
      {selected ? <>
        <p role="status">{t("privateProduct.rowSelected", rowLabel(selected))}</p>
        {!workbookOnly && selected.coordinate.kind === "page" && selected.coordinate.geometry &&
          ["supplier", "declaredOrigin", "partId", "validFrom", "validTo", "documentType"].every((name) =>
            selected.fields.some((item) => item.source.field === name)) &&
          <label><input type="checkbox" name="reviewedBlanketSupplier" /> {t("privateProduct.blanketSupplier")}</label>}
        {!workbookOnly && selected.coordinate.kind === "page" &&
          selected.fields.some((item) => item.source.field === "partId") &&
          selected.fields.some((item) => item.source.field === "suggestedHs") &&
          !selected.fields.some((item) => ["lotId", "supplierId", "productId", "lineId", "supplier"].includes(item.source.field)) &&
          <label><input type="checkbox" name="uniquePartHsOnly" required /> {t("privateProduct.uniquePartHsOnly")}</label>}
        <button type="button" className="btn" onClick={() => switchReceipt(receipt)}>{t("privateProduct.anotherRow")}</button>
      </> : <ReviewedRows receipt={receipt.id} workbookOnly={workbookOnly} select={(row) => {
        setSelected(row);
        onSource(row.source);
      }} />}
    </>}
  </div>;
}
