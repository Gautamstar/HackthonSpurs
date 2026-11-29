import { useEffect, useRef, useState, type FormEvent, type Dispatch, type SetStateAction } from "react";
import { api, apiMode } from "../api/client";
import { ACCEPT_ATTRIBUTE } from "../api/types";
import { FileIcon } from "../components/icons";
import { registerDocument } from "../data/intake/store";
import { t } from "../i18n/messages";
import { UploadBatchProgress } from "./UploadBatchProgress";
import { eligibleUploads, failedUpload, prepareBatch, uploadBatchLimit, type UploadBatch, type UploadEntry, type UploadMode } from "./uploadBatch";
import "./DocumentUploadBatch.css";

interface UploadPanelProps {
  onSelect: () => void;
  onAccepted: (receipt: string) => void;
  batch: UploadBatch;
  setBatch: Dispatch<SetStateAction<UploadBatch>>;
}

/** Submit one or more explicit file operations; continue to the fiche automatically only for a single success. */
export function DocumentUploadPanel({ onSelect, onAccepted, batch, setBatch }: UploadPanelProps) {
  const [dragActive, setDragActive] = useState(false);
  const [busy, setBusy] = useState(false);
  const [navigating, setNavigating] = useState(false);
  const inFlight = useRef(false);
  const mounted = useRef(false);
  const form = useRef<HTMLFormElement>(null);
  const real = apiMode === "http";
  const multiple = real && batch.entries.length > 1;
  const local = eligibleUploads(batch, "local", real);
  const external = eligibleUploads(batch, "ocr", real);
  const workbook = real && batch.entries.some(entry => /\.xlsx$/i.test(entry.file.name));

  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; };
  }, []);

  /** Prepare files and retry keys without sending anything. */
  function selectFiles(files: File[]) {
    if (inFlight.current) return;
    onSelect();
    setBatch(prepareBatch(files, real));
  }

  /** Replace only this file's outcome without touching other rows or their operation keys. */
  function update(entry: UploadEntry, state: UploadEntry["state"]) {
    setBatch(current => ({ ...current, entries: current.entries.map(value =>
      value.localKey === entry.localKey ? { ...value, state } : value) }));
  }

  /** Submit only the files described by this action, in bounded sequence and with the same key on retry. */
  async function upload(event: FormEvent, mode: UploadMode = "local") {
    event.preventDefault();
    if (inFlight.current) return;
    const entries = eligibleUploads(batch, mode, real);
    if (!entries.length) return;
    const one = batch.entries.length === 1 && !batch.duplicated && !batch.omitted;
    inFlight.current = true;
    setBusy(true);
    let success: string | undefined;
    try {
      for (const entry of entries) {
        if (!mounted.current) break;
        update(entry, { kind: "sending", mode });
        try {
          const { id } = await api.upload(entry.file, mode === "ocr" ? entry.ocrKey : entry.localKey, mode === "ocr");
          if (!real) registerDocument(id, entry.file.name);
          if (mounted.current && one) setNavigating(true);
          update(entry, { kind: "accepted", receipt: id, mode });
          success = id;
        } catch (reason) {
          update(entry, failedUpload(reason, mode));
        }
      }
    } finally {
      inFlight.current = false;
      if (mounted.current) setBusy(false);
    }
    if (mounted.current && one && success) {
      form.current?.reset();
      onAccepted(success);
    }
  }

  return (
    <section className="panel" aria-label={t(real ? "hybrid.addDocument" : "docs.uploadTitle")}>
      <div className="panel__head">
        <h2>{t(real ? "hybrid.addDocument" : "docs.uploadTitle")}</h2>
        <span className="muted small">{t("docs.uploadLimit")}</span>
      </div>
      <form onSubmit={upload} ref={form}>
        <label htmlFor="document-file" className={`docs__dropzone ${dragActive ? "docs__dropzone--active" : ""}`}
          onDragOver={(event) => { event.preventDefault(); if (!busy) setDragActive(true); }}
          onDragLeave={() => setDragActive(false)}
          onDrop={(event) => {
            event.preventDefault();
            setDragActive(false);
            if (!busy && event.dataTransfer.files.length > 0) {
              form.current?.reset();
              selectFiles(Array.from(event.dataTransfer.files));
            }
          }}>
          <FileIcon size={24} className="docs__dropzone-icon" />
          <span className="docs__dropzone-title">{t(real ? "demoUpload.drop" : "docs.dropTitle")}</span>
          <span className="docs__dropzone-hint">{t("docs.dropHint")}</span>
          <input id="document-file" type="file" className="visually-hidden" multiple={real}
            accept={real ? undefined : ACCEPT_ATTRIBUTE} disabled={busy}
            onChange={(event) => selectFiles(Array.from(event.target.files ?? []))} />
        </label>
        {batch.duplicated > 0 && <p role="status">{t("demoUpload.duplicates", batch.duplicated)}</p>}
        {batch.omitted > 0 && <p role="status">{t("demoUpload.limitSkipped", uploadBatchLimit, batch.omitted)}</p>}
        {!navigating && <UploadBatchProgress entries={batch.entries} busy={busy} real={real} />}
        {real && <p className="muted small upload-batch__help">{t(multiple ? "demoUpload.localOnly" : "hybrid.localFormats")}</p>}
        {workbook && <p id="upload-workbook-hint" className="docs__hint small">{t("documents.spreadsheetUploadHint")}</p>}
        <div className="docs__upload-actions">
          <button className="btn btn--primary" type="submit" value="local" disabled={!local.length || busy}>
            {t(multiple ? "demoUpload.local" : real ? "documents.uploadDocumentLocally" : "documents.uploadDocument")}
          </button>
          {external.length > 0 && <div className="docs__external">
            <div id="external-processing">
              <p>{multiple ? t("demoUpload.consent") : t("hybrid.consent", external[0].file.name)}</p>
              {multiple && <ul className="upload-batch__consent-files">
                {external.map(({ file, localKey }) => <li key={localKey}>{file.name}</li>)}
              </ul>}
            </div>
            <button className="btn" type="button" value="ocr" disabled={busy}
              aria-describedby="external-processing" onClick={(event) => void upload(event, "ocr")}>{t("documents.sendToOCR")}</button>
          </div>}
          {batch.entries.length > 0 && !busy && <button type="button" className="btn btn--sm" onClick={() => {
            form.current?.reset();
            selectFiles([]);
          }}>{t("docs.clear")}</button>}
        </div>
      </form>
    </section>
  );
}
