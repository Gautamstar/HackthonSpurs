import { useCallback, useState } from "react";
import { getDirectoryPage } from "../api/evidenceDirectory";
import { DEFAULT_DIRECTORY_FILTERS } from "../data/directoryNavigation";
import { ficheHref, isReceiptId } from "../data/receiptRoutes";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { getLanguage } from "../i18n/locale";
import { t } from "../i18n/messages";
import { directoryFormat, directoryTitle } from "./directory/presentation";
import { term } from "./fiche/labels";
import { ReadProblem } from "./fiche/ReadProblem";

/** List the authorized uploads by receipt, never grouping equal product or invoice codes across documents. */
export function ReceiptPassportList() {
  const [cursor, setCursor] = useState<string>();
  const read = useCallback((signal: AbortSignal) => getDirectoryPage("documents", DEFAULT_DIRECTORY_FILTERS,
    undefined, cursor, signal), [cursor]);
  const { state, reload } = usePrivateQuery(read);
  if (state.kind === "error") return <ReadProblem code={state.code} retry={reload} />;
  if (state.kind !== "ready") return <p role="status">{t("fiche.loading")}</p>;
  const { items, nextCursor } = state.data;
  return <section className="panel fiche"><h2>{t("receiptPassport.index")}</h2>
    {items.length ? <ul className="fiche-rows">{items.filter(r => isReceiptId(r.documentId)).map(r => {
      const ready = r.readingState === "Completed" && (r.status === "available" || r.status === "partial");
      return <li key={r.documentId}><a href={ready ? "#/passports/" + r.documentId : ficheHref(r.documentId)}>
        {directoryTitle(r, "documents")}</a>
      <span>{directoryFormat(r.mediaType)} · {new Date(r.createdAt).toLocaleString(getLanguage())} · {r.documentId.slice(0, 8)}</span>
      <small>{term(r.status)}</small></li>;
    })}</ul> : <p>{t("directory.noMatches")}</p>}
    <nav className="fiche-actions">{cursor && <button type="button" onClick={() => setCursor(undefined)}>{t("directory.firstPage")}</button>}
      {nextCursor && <button type="button" onClick={() => setCursor(nextCursor)}>{t("documentInventory.next")}</button>}</nav>
  </section>;
}
