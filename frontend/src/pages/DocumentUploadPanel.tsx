import { useEffect, useRef, useState, type FormEvent } from "react";
import { api, ApiError, apiMode, describeProblem } from "../api/client";
import { ACCEPT_ATTRIBUTE } from "../api/types";
import { FileIcon } from "../components/icons";
import { registerDocument } from "../data/intake/store";
import { t } from "../i18n/messages";
import { decimal } from "../i18n/number";
import { useNotice } from "../i18n/useNotice";

interface UploadPanelProps {
  onSelect: () => void;
  onAccepted: (receipt: string) => void;
}

/** Show file size in the current UI language using the inspector's shared units. */
function formatSize(bytes: number): string {
  if (bytes < 1024) return t("documentInspector.b", bytes);
  if (bytes < 1024 * 1024) return t("documentInspector.kB", decimal(bytes / 1024, 1));
  return t("documentInspector.mB", decimal(bytes / (1024 * 1024), 1));
}

/** Submit one selected file in the chosen mode; notify onSelect before sending and onAccepted after a durable receipt. */
export function DocumentUploadPanel({ onSelect, onAccepted }: UploadPanelProps) {
  const [submission, setSubmission] = useState<{ file: File; localKey: string; ocrKey: string }>();
  const [accepted, setAccepted] = useState<{ name: string; id: string; ocr: boolean }>();
  const [dragActive, setDragActive] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useNotice();
  const inFlight = useRef(false);
  const mounted = useRef(false);
  const form = useRef<HTMLFormElement>(null);
  const real = apiMode === "http";
  const name = submission?.file.name ?? "";
  // Only the local reader returns worksheet cells, which passports and spreadsheet checks need.
  const workbook = real && /\.xlsx$/i.test(name);

  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; };
  }, []);

  /** Keep distinct retry keys for this file's OCR and local submissions without uploading it yet. */
  function selectFile(file?: File) {
    onSelect();
    setSubmission(file ? { file, localKey: crypto.randomUUID(), ocrKey: crypto.randomUUID() } : undefined);
    setAccepted(undefined);
    setError(null);
  }

  /** Send the form using the explicitly selected action and preserve the key when acceptance is uncertain. */
  async function upload(event: FormEvent) {
    event.preventDefault();
    if (!submission || inFlight.current) return;
    const sender = (event.nativeEvent as SubmitEvent).submitter;
    const ocr = real && sender instanceof HTMLButtonElement && sender.value === "ocr";
    if (real && !ocr && !/\.(pdf|xlsx|csv)$/i.test(submission.file.name)) return;
    inFlight.current = true;
    setBusy(true);
    setAccepted(undefined);
    setError(null);
    try {
      const { id } = await api.upload(submission.file, ocr ? submission.ocrKey : submission.localKey, ocr);
      if (!real) registerDocument(id, submission.file.name);
      if (!mounted.current) return;
      setAccepted({ name: submission.file.name, id, ocr });
      setSubmission(undefined);
      form.current?.reset();
      onAccepted(id);
    } catch (reason) {
      if (!mounted.current) return;
      if (reason instanceof ApiError && reason.problem.code === "ocr_disabled") {
        setError(() => describeProblem(reason.problem.code));
      } else if (reason instanceof ApiError && reason.problem.status >= 400 && reason.problem.status < 500) {
        setError(() => describeProblem(reason.problem.code));
        setSubmission(undefined);
        form.current?.reset();
      } else {
        setError(() => t("documents.receiptNotConfirmedRetryThisSubmissionTo"));
      }
    } finally {
      inFlight.current = false;
      if (mounted.current) setBusy(false);
    }
  }

  return (
    <section className="panel" aria-label={t("docs.uploadTitle")}>
      <div className="panel__head">
        <h2>{t("docs.uploadTitle")}</h2>
        <span className="muted small">{t("docs.uploadLimit")}</span>
      </div>
      <form onSubmit={upload} ref={form}>
        <label htmlFor="document-file" className={`docs__dropzone ${dragActive ? "docs__dropzone--active" : ""}`}
          onDragOver={(event) => { event.preventDefault(); if (!busy) setDragActive(true); }}
          onDragLeave={() => setDragActive(false)}
          onDrop={(event) => {
            event.preventDefault();
            setDragActive(false);
            if (!busy && event.dataTransfer.files.length === 1) {
              form.current?.reset();
              selectFile(event.dataTransfer.files[0]);
            }
          }}>
          <FileIcon size={24} className="docs__dropzone-icon" />
          <span className="docs__dropzone-title">{t("docs.dropTitle")}</span>
          <span className="docs__dropzone-hint">{t("docs.dropHint")}</span>
          <input id="document-file" type="file" className="visually-hidden"
            accept={real ? undefined : ACCEPT_ATTRIBUTE} disabled={busy}
            onChange={(event) => selectFile(event.target.files?.[0])} />
        </label>
        {submission && <div className="docs__selected">
          <span className="docs__selected-name" title={submission.file.name}>{submission.file.name}</span>
          <span className="muted small mono">{formatSize(submission.file.size)}</span>
        </div>}
        {real && <p className="muted small">{t("documents.pDFDOCXXLSXPPTXUTF8TXT")}</p>}
        {workbook && <p id="upload-workbook-hint" className="docs__hint small">{t("documents.spreadsheetUploadHint")}</p>}
        <div className="docs__upload-actions">
          {/* The first submit button also answers the Enter key, so spreadsheets list local upload first. */}
          {(workbook ? ["local", "ocr"] : ["ocr", "local"]).map((mode) => {
            const ocrMode = mode === "ocr";
            if (ocrMode ? !real : real && submission && !/\.(pdf|xlsx|csv)$/i.test(name)) return null;
            const primary = !real || ocrMode !== workbook;
            const label = ocrMode ? "documents.sendToOCR" : real ? "documents.uploadDocumentLocally" : "documents.uploadDocument";
            return <button key={mode} type="submit" className={primary ? "btn btn--primary" : "btn"} value={mode}
              disabled={!submission || busy} aria-describedby={workbook ? "upload-workbook-hint" : undefined}>
              {t(ocrMode && busy ? "documents.uploading" : label)}
            </button>;
          })}
          {submission && !busy && <button type="button" className="btn btn--sm" onClick={() => {
            form.current?.reset();
            selectFile();
          }}>{t("docs.clear")}</button>}
        </div>
        {accepted && <div className="docs__alert docs__alert--ok" role="status">
          {t(accepted.ocr ? "docs.uploadAcceptedOcr" : "docs.uploadAcceptedLocal", accepted.name, accepted.id.slice(0, 8))}
        </div>}
        {error && <div className="docs__alert docs__alert--error" role="alert">{error}</div>}
      </form>
    </section>
  );
}
