import { useState } from "react";
import type { ReadResult } from "../../api/types";
import { readingHref } from "../../data/receiptRoutes";
import { t } from "../../i18n/messages";
import { usePrivateRead } from "./usePrivateRead";

/** Provide readable source text even when the local browser's PDF plug-in cannot draw an embedded page. */
export function PdfPageText({ id, zoom }: { id: string; zoom: number }) {
  const result = usePrivateRead<ReadResult>("/api/documents/" + encodeURIComponent(id) + "/result");
  const [picked, setPicked] = useState(0);
  if (!result.data && !result.error) return <p className="original-preview__status" role="status">{t("fiche.loading")}</p>;
  const pages = new Map<number, string[]>();
  for (const f of result.data?.documentId === id ? result.data.fragments : []) {
    if (f.locator.kind !== "page" || !f.text?.trim()) continue;
    const n = f.locator.page;
    if (!pages.has(n)) pages.set(n, []);
    pages.get(n)!.push(f.text);
  }
  const keys = [...pages.keys()].sort((a,b) => a-b), n = keys.includes(picked) ? picked : keys[0];
  if (!n) return <p>{t("demoUx.previewFailed")}</p>;
  return <section className="original-preview__text" aria-label={t("demoUx.pageText")}>
    <header><strong>{t("demoUx.pageText")}</strong><a href={readingHref(id, {kind:"page",page:n})}>{t("directory.openPage", n)}</a></header>
    {keys.length > 1 && <select value={n} aria-label={t("demoUx.pageText")} onChange={e => setPicked(Number(e.target.value))}>
      {keys.map(k => <option key={k} value={k}>{t("directory.location.page", k)}</option>)}</select>}
    <div style={{ fontSize: zoom / 100 + "rem" }}>{pages.get(n)?.map((line,index) => <p key={index}>{line}</p>)}</div>
  </section>;
}
