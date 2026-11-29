import { useEffect, useState } from "react";
import { QRCodeSVG } from "qrcode.react";
import type { DirectoryEntry } from "../api/evidenceDirectory";
import type { ObservedField, RowSelection } from "../api/observations";
import { passportFieldValue, type PassportField } from "../data/dpp/lineQuantity";
import { receiptBuyerDigest, receiptBuyerHref, receiptFieldMask } from "../data/dpp/receiptBuyer";
import { receiptLocation } from "../data/ficheSource";
import { t } from "../i18n/messages";
import { ReceiptPassportSheet } from "./ReceiptPassportSheet";
import { SourceLink } from "./fiche/FicheEvidence";
import { term } from "./fiche/labels";

/** Create an authenticated preview link when the live selection matches the exact current receipt projection. */
function useBuyerLink(entry: DirectoryEntry, fields: ObservedField[], selected: Set<number>, fingerprint: string | null, cursor?: string) {
  const mask = receiptFieldMask(fields.length, selected);
  const [signed, setSigned] = useState<{ mask: string; fingerprint: string; href: string }>();
  useEffect(() => {
    if (!mask || !selected.size || !fingerprint || !globalThis.crypto?.subtle) return;
    let current = true;
    void receiptBuyerDigest(entry, fields, fingerprint, mask).then(digest => {
      if (current) setSigned({ mask, fingerprint, href: receiptBuyerHref(entry.documentId, {
        digest, entry: entry.id, mask, version: entry.projectionVersion!, cursor,
      }) });
    }).catch(() => undefined);
    return () => { current = false; };
  }, [entry, fields, mask, selected, fingerprint, cursor]);
  return signed?.mask === mask && signed.fingerprint === fingerprint ? signed.href : undefined;
}

/** Show the scannable preview and copy its private URL without persisting activity or field values. */
function ReceiptBuyerLink({ href, count, unavailable }: { href?: string; count: number; unavailable: boolean }) {
  const [copied, setCopied] = useState("");
  const [failed, setFailed] = useState("");
  const url = href ? new URL(href, window.location.href).href : undefined;
  /** Confirm success only after copying the URL for this exact selection. */
  async function copy() {
    if (!url) return;
    try {
      await navigator.clipboard.writeText(url);
      setCopied(url);
      setFailed("");
    } catch {
      setFailed(url);
    }
  }
  return <section className="panel qr-card receipt-ps__qr" data-private-passport-qr aria-labelledby="receipt-qr-title">
    <div className="qr-card__text">
      <h2 id="receipt-qr-title">{t("receiptPassport.privateLink")}</h2>
      <p className="muted small">{t("receiptPassport.qrHint")}</p>
      {url ? <div className="qr-card__actions">
        <button type="button" className="btn btn--sm" onClick={() => void copy()}>{copied === url ? t("pp.copied") : t("pp.copyLink")}</button>
        <a href={url} className="btn btn--sm btn--primary qr-card__open" target="_blank" rel="noreferrer">{t("receiptPassport.openBuyer")}</a>
      </div> : <p role="status">{t(unavailable ? "receiptPassport.linkUnavailable" : count ? "receiptPassport.preparingLink" : "receiptPassport.selectOne")}</p>}
      {failed === url && <p role="status">{t("receiptPassport.copyFailed")}</p>}
      <span aria-live="polite" className="visually-hidden">{copied && copied === url ? t("pp.copied") : ""}</span>
    </div>
    {url ? <div className="qr-card__code"><QRCodeSVG value={url} size={195} marginSize={4} title={t("demoUx.privateQr")} /></div> :
      count > 0 && !unavailable && <div className="qr-card__code receipt-ps__qr-pending" aria-hidden="true" />}
  </section>;
}

/** Show a field read from the selected material and control only whether it appears in the private buyer view. */
function SwitchField({ field, i, checked, change, selection }: {
  field: PassportField; i: number; checked: boolean; change: () => void; selection: RowSelection;
}) {
  const id = "receipt-share-" + i;
  const label = term(field.field);
  return <li className="share">
    <div className="share__text">
      <label htmlFor={id} className="share__label">{label}</label>
      <div className="share__value">{passportFieldValue(field)}</div>
      {field.correctedFrom && <small className="muted">{t("reviewedPart.original", field.correctedFrom)}</small>}
      {field.reconciledQuantity && <small className="muted">{t("receiptPassport.quantityCheck", field.literal!)}</small>}
      <div className="share__meta">
        {field.evidence.filter(e => receiptLocation(e.locator)).map((e, key) =>
          <SourceLink key={key} selection={selection} locator={e.locator} />)}
      </div>
    </div>
    <input id={id} type="checkbox" role="switch" className="switch" checked={checked} onChange={change} />
  </li>;
}

const DOCUMENT_FIELDS = new Set(["documentType", "invoiceNumber", "documentDate"]);

/** Prepare the selected receipt material in the sample's two-column layout without approving or publishing anything. */
export function ReceiptPassportEditor({ entry, fingerprint, cursor, fields }: {
  entry: DirectoryEntry; fingerprint: string | null; cursor?: string; fields: PassportField[];
}) {
  const [selected, setSelected] = useState(() => new Set(fields.map((_, i) => i)));
  const selection = { documentId: entry.documentId, rowKey: entry.rowKey!, projectionVersion: entry.projectionVersion! };
  const href = useBuyerLink(entry, fields, selected, fingerprint, cursor);
  const grouped = fields.map((field, i) => ({ field, i }));

  const classification = grouped.find(({ field }) => field.field === "documentConfirmedHs");

  /** Change one field by its source position rather than a translated or duplicate label. */
  function toggle(i: number) {
    setSelected(prev => {
      const next = new Set(prev);
      if (next.has(i)) next.delete(i); else next.add(i);
      return next;
    });
  }

  return <>
    <ReceiptBuyerLink href={href} count={selected.size} unavailable={!fingerprint || fields.length > 256 || !globalThis.crypto?.subtle} />
    <div className="ps__grid">
      <div className="ps__controls">
        {classification && <section className="panel panel--flush ps__section" aria-labelledby="receipt-hs-title">
          <div className="ps__section-head"><h2 id="receipt-hs-title">{t("receiptPassport.documentHs")}</h2></div>
          <ul className="share-list"><SwitchField field={classification.field} i={classification.i} selection={selection}
            checked={selected.has(classification.i)} change={() => toggle(classification.i)} /></ul>
        </section>}
        <section className="panel panel--flush ps__section" aria-labelledby="receipt-share-title">
          <div className="ps__section-head">
            <h2 id="receipt-share-title">{t("pp.fieldsToShare")}</h2>
            <span className="muted small">{t("receiptPassport.selectedCount", selected.size, fields.length)}</span>
          </div>
          <ul className="share-list">
            {grouped.filter(({ field }) => field.field !== "documentConfirmedHs" && !DOCUMENT_FIELDS.has(field.field)).map(({ field, i }) =>
              <SwitchField key={i} field={field} i={i} selection={selection} checked={selected.has(i)} change={() => toggle(i)} />)}
          </ul>
          {grouped.some(({ field }) => DOCUMENT_FIELDS.has(field.field)) &&
          <details className="receipt-ps__document-fields">
            <summary>{t("receiptPassport.documentFields")}</summary>
            <ul className="share-list">
              {grouped.filter(({ field }) => DOCUMENT_FIELDS.has(field.field)).map(({ field, i }) =>
                <SwitchField key={i} field={field} i={i} selection={selection} checked={selected.has(i)} change={() => toggle(i)} />)}
            </ul>
          </details>}
        </section>
      </div>
      <section className="panel panel--flush ps__preview" aria-labelledby="receipt-preview-label">
        <h2 className="ps__preview-label" id="receipt-preview-label">{t("pp.buyerPreview")}</h2>
        <div className="ps__preview-body"><ReceiptPassportSheet fields={fields.filter((_, i) => selected.has(i))} /></div>
      </section>
    </div>
  </>;
}
