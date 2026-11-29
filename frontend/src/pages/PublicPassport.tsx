import { t } from "../i18n/messages";
import { t as msg } from "../i18n/messages";
import { setPublicLanguage, type Language } from "../i18n/locale";
import { useEffect, useLayoutEffect } from "react";
import { PassportView } from "../components/PassportView";
import type { Passport } from "../data/types";

interface PublicPassportProps {
  passport: Passport;
  productId: string;
  share: number[];
  lots: boolean;
  language?: Language;
}

/** Render a synthetic passport when its product matches the URL and limit output to requested eligible fields and lot visibility. */
export function PublicPassport({ passport, productId, share, lots, language }: PublicPassportProps) {
  useLayoutEffect(() => { setPublicLanguage(language); return () => setPublicLanguage(); }, [language]);
  useEffect(() => {
    document.title = msg("publicPassport.productPassport", productId);
  }, [productId, language]);

  if (passport.productId !== productId) {
    return (
      <div className="theme-light" style={{ minHeight: "100%", background: "var(--bg)", color: "var(--ink)" }}>
        <p style={{ margin: 0, padding: 24 }}>{msg("publicPassport.noPassportIsPublishedFor")} {productId}.</p>
      </div>
    );
  }
  const shared = new Set(share.flatMap((i) => {
    const field = passport.fields[i];
    return field?.status === "verified" || field?.status === "missing" ? [field.label] : [];
  }));
  return (
    <div className="theme-light" style={{ minHeight: "100%", background: "var(--bg)" }}>
      <div style={{ maxWidth: 560, margin: "0 auto", minHeight: "100%" }}>
        <p className="notice">{t("hybrid.demoPublic")}</p>
        <PassportView passport={passport} shared={shared} showLots={lots} />
      </div>
    </div>
  );
}
