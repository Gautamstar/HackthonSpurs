import { useCallback, useState } from "react";
import { getDirectoryPage, type DirectoryEntry, type DirectoryPage } from "../api/evidenceDirectory";
import { validCaseRow } from "../api/proofCases";
import { DEFAULT_DIRECTORY_FILTERS } from "../data/directoryNavigation";
import { passportFields } from "../data/dpp/receiptBuyer";
import { ficheHref, isReceiptId } from "../data/receiptRoutes";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { getLanguage } from "../i18n/locale";
import { t } from "../i18n/messages";
import { directoryFormat, directoryStatus, directoryTitle } from "./directory/presentation";
import { ReadProblem } from "./fiche/ReadProblem";
import "./ReceiptPassportList.css";

const MATERIAL_SAMPLE_SIZE = 50;

/** Derive a private draft only from cited material at the current version, never from reading success alone. */
function passportState(document: DirectoryEntry, sample?: DirectoryPage) {
  if (document.readingState !== "Completed" || !["available", "partial"].includes(document.status))
    return "receiptPassport.unavailable";
  const version = document.projectionVersion;
  if (version === null) return "receiptPassport.unconfirmed";
  const sameReceipt = sample?.items.filter((row) => row.documentId === document.documentId) ?? [];
  if (sameReceipt.some((row) => row.kind === "material" && row.projectionVersion === version && row.rowKey &&
    validCaseRow({ documentId: row.documentId, projectionVersion: version, rowKey: row.rowKey }) && !!passportFields(row).length))
    return "receiptPassport.draft";
  return sample?.nextCursor === null && sameReceipt.every((row) => row.projectionVersion === document.projectionVersion)
    ? "receiptPassport.noMaterial" : "receiptPassport.unconfirmed";
}

/** List one row per upload and check passport evidence with one bounded workspace read, not per-document lookups. */
export function ReceiptPassportList() {
  const [cursor, setCursor] = useState<string>();
  const read = useCallback((signal: AbortSignal) => getDirectoryPage("documents", DEFAULT_DIRECTORY_FILTERS,
    undefined, cursor, signal), [cursor]);
  const { state, reload } = usePrivateQuery(read);
  const shouldCheck = state.kind === "ready" && state.data.items.some((row) =>
    row.readingState === "Completed" && ["available", "partial"].includes(row.status));
  const readMaterials = useCallback((signal: AbortSignal) => shouldCheck ? getDirectoryPage("materials",
    DEFAULT_DIRECTORY_FILTERS, undefined, undefined, signal, MATERIAL_SAMPLE_SIZE) : Promise.resolve(undefined), [shouldCheck]);
  const materialStatus = usePrivateQuery(readMaterials).state;
  if (state.kind === "error") return <ReadProblem code={state.code} retry={reload} />;
  if (state.kind !== "ready") return <p role="status">{t("fiche.loading")}</p>;
  const { items, nextCursor } = state.data;
  const visible = items.filter((row) => isReceiptId(row.documentId));
  const dates = new Intl.DateTimeFormat(getLanguage(), { dateStyle: "medium", timeStyle: "short" });
  const sample = materialStatus.kind === "ready" ? materialStatus.data : undefined;
  return <section className="panel receipt-passport-list" aria-labelledby="receipt-passport-list-title">
    <h2 id="receipt-passport-list-title">{t("receiptPassport.index")}</h2>
    {visible.length ? <table className="receipt-passport-list__table" role="table" aria-labelledby="receipt-passport-list-title">
      <thead role="rowgroup"><tr role="row">
        <th scope="col" role="columnheader">{t("directory.title")}</th>
        <th scope="col" role="columnheader">{t("directory.received")}</th>
        <th scope="col" role="columnheader">{t("directory.status")}</th>
        <th scope="col" role="columnheader">{t("receiptPassport.statusHeader")}</th>
        <th scope="col" role="columnheader">{t("receiptPassport.actionHeader")}</th>
      </tr></thead>
      <tbody role="rowgroup">{visible.map((row) => {
        const passport = passportState(row, sample);
        const open = passport === "receiptPassport.draft" || passport === "receiptPassport.unconfirmed";
        const labelId = "passport-document-" + row.documentId;
        return <tr key={row.documentId} role="row">
          <th scope="row" role="rowheader" id={labelId}>
            {directoryTitle(row, "documents")}
            <span className="receipt-passport-list__meta">{directoryFormat(row.mediaType)} · {row.documentId.slice(0, 8)}</span>
          </th>
          <td role="cell"><span className="receipt-passport-list__mobile-label" aria-hidden="true">{t("directory.received")}</span>
            <time dateTime={row.createdAt}>{dates.format(new Date(row.createdAt))}</time></td>
          <td role="cell"><span className="receipt-passport-list__mobile-label" aria-hidden="true">{t("directory.status")}</span>
            {directoryStatus(row)}</td>
          <td role="cell"><span className="receipt-passport-list__mobile-label" aria-hidden="true">{t("receiptPassport.statusHeader")}</span>
            <span className="receipt-passport-list__status" data-draft={passport === "receiptPassport.draft" || undefined}>{t(passport)}</span></td>
          <td role="cell" className="receipt-passport-list__action">
            <a className={passport === "receiptPassport.draft" ? "btn btn--primary" : "btn"}
              aria-describedby={labelId} href={open ? "#/passports/" + row.documentId : ficheHref(row.documentId)}>
              {t(open ? "receiptPassport.view" : "receiptPassport.reviewDocument")}
            </a>
          </td>
        </tr>;
      })}</tbody>
    </table> : <p role="status">{t("directory.noMatches")}</p>}
    {(cursor || nextCursor) && <nav className="fiche-actions" aria-label={t("receiptPassport.index")}>
      {cursor && <button className="btn" type="button" onClick={() => setCursor(undefined)}>{t("directory.firstPage")}</button>}
      {nextCursor && <button className="btn" type="button" onClick={() => setCursor(nextCursor)}>{t("documentInventory.next")}</button>}
    </nav>}
  </section>;
}
