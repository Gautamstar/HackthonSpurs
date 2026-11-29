import { useCallback, useState } from "react";
import { getDirectoryPage } from "../api/evidenceDirectory";
import { observationsUrl, type ObservationPage } from "../api/observations";
import { validCaseRow } from "../api/proofCases";
import { DEFAULT_DIRECTORY_FILTERS, directoryHref } from "../data/directoryNavigation";
import { ficheHref } from "../data/receiptRoutes";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { t } from "../i18n/messages";
import { directoryFormat } from "./directory/presentation";
import { FicheFields } from "./fiche/FicheEvidence";
import { ReadProblem } from "./fiche/ReadProblem";
import { usePrivateRead } from "./fiche/usePrivateRead";
import { PrivateQrLink } from "./PrivatePassportQr";

/** Display only located material facts from this upload, with no cross-document joins, approval or publication. */
export function ReceiptPassport({ id }: { id: string }) {
  const publication = usePrivateRead<ObservationPage>(observationsUrl(id));
  const [cursor, setCursor] = useState<string>();
  const read = useCallback((signal: AbortSignal) => getDirectoryPage("materials", DEFAULT_DIRECTORY_FILTERS,
    { documentId: id }, cursor, signal), [id, cursor]);
  const { state, reload } = usePrivateQuery(read);
  const doc = publication.data;
  if (publication.error) return <ReadProblem code={publication.error} retry={publication.retry} />;
  if (state.kind === "error") return <ReadProblem code={state.code} retry={reload} />;
  if (!doc || state.kind !== "ready") return <p role="status">{t("fiche.loading")}</p>;
  const { items, nextCursor } = state.data;
  if (doc.documentId !== id || items.some(r => r.documentId !== id || r.projectionVersion !== doc.projectionVersion ||
    r.kind !== "material" || !r.rowKey || !validCaseRow({ documentId: id, rowKey: r.rowKey, projectionVersion: doc.projectionVersion })))
    return <p role="alert">{t("demoArticles.changed")}</p>;
  const records = items.map(r => ({ rowKey: r.rowKey!, fields: r.fields.filter(f => f.field !== "sourceText" &&
    f.status === "candidate" && f.literal?.trim() && f.evidence.length) })).filter(r => r.fields.length);
  const href = window.location.origin + window.location.pathname + "#/passports/" + encodeURIComponent(id);
  return <section className="panel fiche" data-passport-scope="receipt">
    <a href={ficheHref(id)}>{t("demoPassport.backTable")}</a>
    <h2>{t("receiptPassport.title")}</h2><p>{t("fiche.source")}: {directoryFormat(doc.mediaType)} · {id.slice(0, 8)}</p><p>{t("demoPassport.scope")}</p>
    {records.map(({ rowKey, fields }) => {
      const part = fields.find(f => f.field === "partId" || f.field === "productId")?.literal;
      const description = fields.find(f => f.field === "description")?.literal;
      return <section key={rowKey}><h3>{[part, description].filter(Boolean).join(" · ") || t("directory.materials")}</h3>
        <FicheFields selection={{ documentId: id, rowKey, projectionVersion: doc.projectionVersion }} fields={fields} />
      </section>;
    })}
    {!records.length && <p role="status">{t("receiptPassport.empty")} <a href={directoryHref("exceptions", { documentId: id })}>
      {t("demoPassport.attention")}</a></p>}
    <nav className="fiche-actions">{cursor && <button type="button" onClick={() => setCursor(undefined)}>{t("directory.firstPage")}</button>}
      {nextCursor && <button type="button" onClick={() => setCursor(nextCursor)}>{t("documentInventory.next")}</button>}</nav>
    {!!records.length && <PrivateQrLink href={href} documentScope />}
  </section>;
}
