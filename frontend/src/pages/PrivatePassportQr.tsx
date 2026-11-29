import { QRCodeSVG } from "qrcode.react";
import { useEffect, useState } from "react";
import { draftDigest } from "../data/dpp/draftLink";
import { t } from "../i18n/messages";

export interface DraftPublication { documentId: string; version: number; fingerprint: string }

/** Encode only an authenticated, same-origin draft reference. Nothing is published or approved by displaying it. */
export function PrivatePassportQr({ publication, productId }: { publication: DraftPublication; productId: string }) {
  const { documentId, version, fingerprint } = publication;
  const [reference, setReference] = useState<{ key: string; token: string }>();
  const key = JSON.stringify([documentId, version, fingerprint, productId]);
  useEffect(() => {
    let active = true;
    if (globalThis.crypto?.subtle) void draftDigest(documentId, version, fingerprint, productId).then(token => {
      if (active) setReference({ key, token });
    }).catch(() => { /* The existing authenticated detail remains usable without a QR. */ });
    return () => { active = false; };
  }, [documentId, version, fingerprint, productId, key]);
  if (reference?.key !== key) return null;
  const href = `${window.location.origin}${window.location.pathname}#/passports/${documentId}?draft=${reference.token}&projectionVersion=${version}`;
  return <PrivateQrLink href={href} />;
}

/** Show an internal QR and a plain link to the same authenticated passport. */
export function PrivateQrLink({ href, documentScope = false }: { href: string; documentScope?: boolean }) {
  return <details className="panel private-proof" data-private-passport-qr>
    <summary>{t("demoUx.privateQr")}</summary>
    <p>{t(documentScope ? "receiptPassport.qrHint" : "demoUx.privateQrHint")}</p>
    <QRCodeSVG value={href} size={184} marginSize={4} title={t("demoUx.privateQr")} />
    <p><a href={href}>{t("demoUx.openInternal")}</a></p>
  </details>;
}
