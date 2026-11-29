import { useCallback, useEffect, useState } from "react";
import { getDirectoryPage, type DirectoryEntry } from "../api/evidenceDirectory";
import { observationsUrl, type ObservationPage } from "../api/observations";
import { validCaseRow } from "../api/proofCases";
import { DEFAULT_DIRECTORY_FILTERS, directoryHref } from "../data/directoryNavigation";
import { passportFields, passportValue, receiptBuyerDigest, receiptMaskIndices, type ReceiptBuyerSelection } from "../data/dpp/receiptBuyer";
import { ficheHref } from "../data/receiptRoutes";
import { usePrivateQuery } from "../data/usePrivateQuery";
import { t } from "../i18n/messages";
import { directoryFormat } from "./directory/presentation";
import { ReadProblem } from "./fiche/ReadProblem";
import { usePrivateRead } from "./fiche/usePrivateRead";
import { ReceiptPassportEditor } from "./ReceiptPassportEditor";
import { ReceiptPassportSheet } from "./ReceiptPassportSheet";
import "./Passports.css";
import "./ReceiptPassport.css";

/** Render a buyer selection only when its digest still matches this authenticated material and field subset. */
function SelectedBuyer({ entry, fingerprint, pin }: { entry: DirectoryEntry; fingerprint: string; pin: ReceiptBuyerSelection }) {
  const [fields] = useState(() => passportFields(entry));
  const [state, setState] = useState<"waiting" | "valid" | "invalid">("waiting");
  useEffect(() => {
    let active = true;
    void receiptBuyerDigest(entry, fields, fingerprint, pin.mask).then(digest => {
      if (active) setState(digest === pin.digest ? "valid" : "invalid");
    }).catch(() => { if (active) setState("invalid"); });
    return () => { active = false; };
  }, [entry, fields, fingerprint, pin]);
  const selected = receiptMaskIndices(pin.mask, fields.length);
  if (!selected || state === "invalid") return <p role="alert">{t("receiptPassport.invalidLink")}</p>;
  if (state === "waiting") return <p role="status">{t("fiche.loading")}</p>;
  return <ReceiptPassportSheet fields={fields.filter((_, i) => selected.has(i))} />;
}

/** Name a material using only its currently retrieved, cited product identity. */
function materialName(entry: DirectoryEntry) {
  const fields = passportFields(entry);
  return [passportValue(fields, ["partId", "productId"]), passportValue(fields, ["description"])]
    .filter(Boolean).join(" · ") || t("directory.materials");
}

/** Read and prepare one material at a time from this upload, or open its pinned private buyer view. */
export function ReceiptPassport({ id, buyer, invalidBuyer = false }: {
  id: string; buyer?: ReceiptBuyerSelection; invalidBuyer?: boolean;
}) {
  const publication = usePrivateRead<ObservationPage>(invalidBuyer ? null : observationsUrl(id));
  const [cursors, setCursors] = useState<(string | undefined)[]>([undefined]);
  const [selected, setSelected] = useState<string>();
  const cursor = buyer ? buyer.cursor : cursors[cursors.length - 1];
  const read = useCallback((signal: AbortSignal) => invalidBuyer ? Promise.resolve(undefined) :
    getDirectoryPage("materials", DEFAULT_DIRECTORY_FILTERS, { documentId: id }, cursor, signal), [id, cursor, invalidBuyer]);
  const { state, reload } = usePrivateQuery(read);
  const receiptHref = "#/passports/" + encodeURIComponent(id);
  const doc = publication.data;
  if (invalidBuyer) return <p role="alert">{t("receiptPassport.invalidLink")} <a href={receiptHref}>{t("receiptPassport.backEditor")}</a></p>;
  if (publication.error) return <ReadProblem code={publication.error} retry={publication.retry} />;
  if (state.kind === "error") return <ReadProblem code={state.code} retry={reload} />;
  if (!doc || state.kind !== "ready" || !state.data) return <p role="status">{t("fiche.loading")}</p>;
  const { items, nextCursor } = state.data;
  if (doc.documentId !== id || items.length > 0 && doc.readingState !== "Completed" || items.some(r => r.documentId !== id || r.projectionVersion !== doc.projectionVersion ||
    r.kind !== "material" || !r.rowKey || !validCaseRow({ documentId: id, rowKey: r.rowKey, projectionVersion: doc.projectionVersion })))
    return <p role="alert">{t("demoArticles.changed")}</p>;
  const candidates = items.filter(r => passportFields(r).length > 0);
  const entry = buyer ? candidates.find(r => r.id === buyer.entry) : candidates.find(r => r.id === selected) ?? candidates[0];
  const entryKey = entry && JSON.stringify([entry.id, doc.sourceFingerprint, entry.fields]);
  if (buyer) return <section className="ps receipt-ps receipt-ps--buyer" data-passport-scope="receipt">
    <a href={receiptHref}>{t("receiptPassport.backEditor")}</a>
    <h2>{t("receiptPassport.privateBuyerTitle")}</h2>
    {entry && doc.sourceFingerprint && buyer.version === doc.projectionVersion ?
      <SelectedBuyer key={entryKey} entry={entry} fingerprint={doc.sourceFingerprint} pin={buyer} /> :
      <p role="alert">{t("receiptPassport.invalidLink")}</p>}
  </section>;

  return <section className="ps receipt-ps" data-passport-scope="receipt">
    <nav className="receipt-ps__navigation" aria-label={t("directory.navigation")}>
      <a href="#/passports">{t("receiptPassport.index")}</a>
      <a href={ficheHref(id)}>{t("demoPassport.backTable")}</a>
      {candidates.length > 1 && <label>{t("receiptPassport.material")}{" "}
        <select value={entry?.id} onChange={e => setSelected(e.target.value)}>
          {candidates.map(item => <option key={item.id} value={item.id}>{materialName(item)}</option>)}
        </select>
      </label>}
      {cursors.length > 1 && <button type="button" className="btn btn--sm" onClick={() =>
        setCursors(prev => prev.slice(0, -1))}>{t("documentInventory.previous")}</button>}
      {nextCursor && <button type="button" className="btn btn--sm" onClick={() =>
        setCursors(prev => [...prev, nextCursor])}>{t("documentInventory.next")}</button>}
    </nav>
    <header className="ps__head">
      <h2>{entry ? materialName(entry) : t("receiptPassport.title")}</h2>
      <p className="ps__summary"><span className="stamp pp__status pp__status--pending">{t("receiptPassport.readStatus")}</span>
        <span className="muted small">{t("fiche.source")}: {directoryFormat(doc.mediaType)} · {id.slice(0, 8)}</span>
        {entry && <button className="btn btn--sm" type="button" onClick={() =>
          window.document.getElementById("receipt-buyer-link")?.focus()}>{t("receiptPassport.privateLink")}</button>}
      </p>
    </header>
    <p className="notice">{t("demoPassport.scope")}</p>
    {entry ? <ReceiptPassportEditor key={entryKey} entry={entry} fingerprint={doc.sourceFingerprint} cursor={cursor} /> :
      <p role="status">{t("receiptPassport.empty")} <a href={directoryHref("exceptions", { documentId: id })}>
        {t("demoPassport.attention")}</a></p>}
  </section>;
}
