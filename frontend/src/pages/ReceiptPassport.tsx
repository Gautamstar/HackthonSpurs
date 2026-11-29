import { useCallback, useEffect, useMemo, useState } from "react";
import { reviewedPart, useReviewedParts, type ReviewedPart } from "../data/dpp/reviewedPart";
import { isPrintedComponent } from "../data/printedBom";
import { api } from "../api/client";
import { pendingLineQuantity, reconcileLineQuantity, type PassportField } from "../data/dpp/lineQuantity";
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
function SelectedBuyer({ entry, fingerprint, pin, fields, original }: {
  entry: DirectoryEntry; fingerprint: string; pin: ReceiptBuyerSelection; fields: PassportField[]; original: PassportField[];
}) {
  const [state, setState] = useState<"waiting" | "invalid" | PassportField[]>("waiting");
  useEffect(() => {
    let active = true;
    /** Preserve old selections without exposing a quantity that was not part of their field digest. */
    async function verify() {
      for (const options of fields === original ? [fields] : [original, fields]) {
        const selected = receiptMaskIndices(pin.mask, options.length);
        if (selected && await receiptBuyerDigest(entry, options, fingerprint, pin.mask) === pin.digest) {
          if (active) setState(options.filter((_, i) => selected.has(i)));
          return;
        }
      }
      if (active) setState("invalid");
    }
    void verify().catch(() => { if (active) setState("invalid"); });
    return () => { active = false; };
  }, [entry, fields, original, fingerprint, pin]);
  if (state === "invalid") return <p role="alert">{t("receiptPassport.invalidLink")}</p>;
  if (state === "waiting") return <p role="status">{t("fiche.loading")}</p>;
  return <ReceiptPassportSheet fields={state} />;
}

/** Load supporting arithmetic only for a selected private material that actually needs disambiguation. */
function PassportMaterial({ entry, fingerprint, pin, cursor, correction }: {
  entry: DirectoryEntry; fingerprint: string | null; pin?: ReceiptBuyerSelection; cursor?: string; correction?: ReviewedPart;
}) {
  const original = useMemo(() => passportFields(entry), [entry]);
  const needed = !!fingerprint && pendingLineQuantity(entry);
  const read = useCallback(async (signal: AbortSignal) => needed && fingerprint ?
    reconcileLineQuantity(entry, fingerprint, await api.result(entry.documentId, signal)) : undefined, [needed, entry, fingerprint]);
  const { state } = usePrivateQuery(read);
  const proof = state.kind === "ready" ? state.data : undefined;
  const raw = useMemo(() => proof ? [...original, proof] : original, [original, proof]);
  const value = correction?.value, from = correction?.raw, version = correction?.version;
  const fields = useMemo(() => value ? raw.map(f => f.field === "partId" && f.literal === from ?
    { ...f, literal: value, normalized: value, correctedFrom: from, decisionVersion: version } : f) : raw,
  [raw, value, from, version]);
  if (needed && state.kind === "loading") return <p role="status">{t("fiche.loading")}</p>;
  return pin && fingerprint ? <SelectedBuyer entry={entry} fields={fields} original={original} fingerprint={fingerprint} pin={pin} /> :
    <ReceiptPassportEditor entry={entry} fields={fields} fingerprint={fingerprint} cursor={cursor} />;
}

/** Name a material using only its currently retrieved, cited product identity. */
function materialName(entry: DirectoryEntry, correction?: ReviewedPart) {
  const fields = passportFields(entry);
  return [correction?.value ?? passportValue(fields, ["partId", "productId"]), passportValue(fields, ["description"])]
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
  const reviews = useReviewedParts(state.kind === "ready" && state.data?.items.some(isPrintedComponent) ? id : undefined);
  if (invalidBuyer) return <p role="alert">{t("receiptPassport.invalidLink")} <a href={receiptHref}>{t("receiptPassport.backEditor")}</a></p>;
  if (publication.error) return <ReadProblem code={publication.error} retry={publication.retry} />;
  if (state.kind === "error") return <ReadProblem code={state.code} retry={reload} />;
  if (reviews.loading || !doc || state.kind !== "ready" || !state.data) return <p role="status">{t("fiche.loading")}</p>;
  const { items, nextCursor } = state.data;
  if (doc.documentId !== id || items.length > 0 && doc.readingState !== "Completed" || items.some(r => r.documentId !== id || r.projectionVersion !== doc.projectionVersion ||
    r.kind !== "material" || !r.rowKey || !validCaseRow({ documentId: id, rowKey: r.rowKey, projectionVersion: doc.projectionVersion })))
    return <p role="alert">{t("demoArticles.changed")}</p>;
  const candidates = items.filter(r => passportFields(r).length > 0);
  const entry = buyer ? candidates.find(r => r.id === buyer.entry) : candidates.find(r => r.id === selected) ?? candidates[0];
  const correction = entry && reviewedPart(entry, reviews.items);
  const entryKey = entry && JSON.stringify([entry.id, doc.sourceFingerprint, entry.fields, correction?.version]);
  if (buyer) return <section className="ps receipt-ps receipt-ps--buyer" data-passport-scope="receipt">
    <a href={receiptHref}>{t("receiptPassport.backEditor")}</a>
    <h2>{t("receiptPassport.privateBuyerTitle")}</h2>
    {entry && doc.sourceFingerprint && buyer.version === doc.projectionVersion ?
      <PassportMaterial key={entryKey} entry={entry} correction={correction} fingerprint={doc.sourceFingerprint} pin={buyer} /> :
      <p role="alert">{t("receiptPassport.invalidLink")}</p>}
  </section>;

  return <section className="ps receipt-ps" data-passport-scope="receipt">
    <nav className="receipt-ps__navigation" aria-label={t("directory.navigation")}>
      <a href="#/passports">{t("receiptPassport.index")}</a>
      <a href={ficheHref(id)}>{t("demoPassport.backTable")}</a>
      {candidates.length > 1 && <label>{t("receiptPassport.material")}{" "}
        <select value={entry?.id} onChange={e => setSelected(e.target.value)}>
          {candidates.map(item => <option key={item.id} value={item.id}>{materialName(item, reviewedPart(item, reviews.items))}</option>)}
        </select>
      </label>}
      {cursors.length > 1 && <button type="button" className="btn btn--sm" onClick={() =>
        setCursors(prev => prev.slice(0, -1))}>{t("documentInventory.previous")}</button>}
      {nextCursor && <button type="button" className="btn btn--sm" onClick={() =>
        setCursors(prev => [...prev, nextCursor])}>{t("documentInventory.next")}</button>}
    </nav>
    <header className="ps__head">
      <h2>{entry ? materialName(entry, correction) : t("receiptPassport.title")}</h2>
      <p className="ps__summary">
        <span className="muted small">{t("fiche.source")}: {directoryFormat(doc.mediaType)} · {id.slice(0, 8)}</span>
      </p>
    </header>
    {reviews.failed && <p role="status">{t("reviewedPart.unavailable")}</p>}
    <p className="notice">{t("demoPassport.scope")}</p>
    {entry ? <PassportMaterial key={entryKey} entry={entry} correction={correction} fingerprint={doc.sourceFingerprint} cursor={cursor} /> :
      <p role="status">{t("receiptPassport.empty")} <a href={directoryHref("exceptions", { documentId: id })}>
        {t("demoPassport.attention")}</a></p>}
  </section>;
}
