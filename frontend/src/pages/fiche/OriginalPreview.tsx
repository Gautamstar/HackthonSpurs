import { useEffect, useState } from "react";
import { documentOriginalUrl } from "../../api/storage";
import { workspaceFetch } from "../../api/workspaceFetch";
import { t } from "../../i18n/messages";
import { PdfPageText } from "./PdfPageText";
import "./OriginalPreview.css";

/** Check signatures in addition to the receipt media type before passing bytes to a native image/PDF viewer. */
async function matchesFormat(blob: Blob, media: string) {
  const b = new Uint8Array(await blob.slice(0, 8).arrayBuffer());
  const prefix = media === "application/pdf" ? [37, 80, 68, 70, 45] :
    media === "image/png" ? [137, 80, 78, 71, 13, 10, 26, 10] : [255, 216, 255];
  return blob.type === media && prefix.every((value, n) => value === b[n]);
}

/** Load a private original only on request; revoke its local preview on close, source change or sign-out. */
export function OriginalPreview({ id, media }: { id: string; media: string }) {
  const [open, setOpen] = useState(false);
  const [source, setSource] = useState(""), [failed, setFailed] = useState(false), [zoom, setZoom] = useState(100);
  useEffect(() => {
    if (!open) return;
    const cancel = new AbortController();
    let objectUrl: string | undefined;
    void workspaceFetch(documentOriginalUrl(id), { signal: cancel.signal, redirect: "error" }).then(async response => {
      if (!response.ok || response.headers.get("Content-Type")?.split(";")[0] !== media) throw new Error();
      const blob = await response.blob();
      if (!await matchesFormat(blob, media)) throw new Error();
      if (!cancel.signal.aborted) { objectUrl = URL.createObjectURL(blob); setSource(objectUrl); }
    }).catch(() => { if (!cancel.signal.aborted) setFailed(true); });
    return () => { cancel.abort(); if (objectUrl) URL.revokeObjectURL(objectUrl); };
  }, [open, id, media]);
  if (!["application/pdf", "image/png", "image/jpeg"].includes(media)) return null;
  return <details className="original-preview" onToggle={e => {
    const next = e.currentTarget.open;
    if (!next) { setSource(""); setFailed(false); setZoom(100); }
    setOpen(next);
  }}><summary>{t("demoUx.preview")}</summary>
    {open && (failed ? <p className="original-preview__status" role="status">{t("demoUx.previewFailed")}</p> : !source ? <p className="original-preview__status" role="status">{t("fiche.loading")}</p> :
      <><label className="original-preview__tools">{t("demoUx.zoom")} <select value={zoom} onChange={e => setZoom(Number(e.target.value))}>
        {[75, 100, 150, 200].map(n => <option key={n} value={n}>{n}%</option>)}</select></label>
      <div className="original-preview__viewport" role="region" aria-label={t("demoUx.preview")} tabIndex={0}>
        {media === "application/pdf" ? <><PdfPageText id={id} zoom={zoom} />
          <details className="original-preview__native"><summary>{t("demoUx.pdfNative")}</summary>
            <p><a href={source + "#zoom=" + zoom} target="_blank" rel="noopener noreferrer">{t("documentInspector.openOriginal")}</a></p>
            <object type="application/pdf" data={source + "#zoom=" + zoom} aria-label={t("demoUx.preview")}>
              <p>{t("demoUx.previewFailed")}</p></object></details></> :
          <img alt={t("demoUx.preview")} src={source} style={{ width: zoom + "%" }} onError={() => setFailed(true)} />}
      </div></>)}
  </details>;
}
