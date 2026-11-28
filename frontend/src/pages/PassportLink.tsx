import { useState } from "react";
import { QRCodeSVG } from "qrcode.react";
import { logActivity } from "../data/settings";
import { t } from "../i18n/messages";

interface PassportLinkProps {
  url: string;
  productId: string;
  fieldCount: number;
}

/** Display the sanitized synthetic passport URL, and record the productId and fieldCount after copying it. */
export function PassportLink({ url, productId, fieldCount }: PassportLinkProps) {
  const [copied, setCopied] = useState(false);

  /** Copy the current link and report success only after the clipboard write completes. */
  async function copy() {
    try {
      await navigator.clipboard.writeText(url);
      logActivity(t("passports.copiedPassportLink"), t("passports.1FieldsShared", productId, fieldCount));
      setCopied(true);
      setTimeout(() => setCopied(false), 2000);
    } catch {
      setCopied(false);
    }
  }

  return (
    <section className="panel qr-card" aria-labelledby="qr-title">
      <div className="qr-card__code">
        <QRCodeSVG value={url} size={148} marginSize={2} title={t("passports.qRCodeForThePassport", productId)} />
      </div>
      <div className="qr-card__text">
        <h2 id="qr-title">{t("pp.buyerLink")}</h2>
        <div className="qr-card__actions">
          <button type="button" className="btn btn--sm" onClick={copy}>
            {copied ? t("pp.copied") : t("pp.copyLink")}
          </button>
          <a className="btn btn--sm btn--primary qr-card__open" href={url} target="_blank" rel="noreferrer">
            {t("pp.openBuyer")}
          </a>
        </div>
        <span className="visually-hidden" aria-live="polite">{copied ? t("pp.copied") : ""}</span>
      </div>
    </section>
  );
}
