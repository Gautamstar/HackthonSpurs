import { useEffect, useRef, useState, type FormEvent } from "react";
import { api, ApiError, apiMode, describeProblem } from "../api/client";
import { ACCEPT_ATTRIBUTE } from "../api/types";
import { FileIcon } from "../components/icons";
import { registerDocument } from "../data/intake/store";
import { t } from "../i18n/messages";
import { useNotice } from "../i18n/useNotice";
import { formatSize } from "./fileSize";
import { UploadQueue } from "./UploadQueue";

interface UploadPanelProps {
  onSelect: () => void;
  onAccepted: (receipt: string) => void;
  /** Remember a receipt from a multi-file upload without leaving the page. */
  onQueued: (receipt: string) => void;
}

/** Submit one selected file in the chosen mode; notify onSelect before sending and onAccepted after a durable receipt. */
export function DocumentUploadPanel({ onSelect, onAccepted, onQueued }: UploadPanelProps) {
  const [submission, setSubmission] = useState<{ file: File; localKey: string; ocrKey: string }>();
  const [accepted, setAccepted] = useState<{ name: string; id: string; ocr: boolean }>();
  const [queue, setQueue] = useState<File[]>();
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

  /** One file keeps the single-file form; several open the queue, where each still gets its own decision. */
  function selectFiles(list?: FileList | null) {
    if (real && list && list.length > 1) {
      onSelect();
      setSubmission(undefined);
      setAccepted(undefined);
      setError(null);
      setQueue(Array.from(list));
      return;
    }
    selectFile(list?.[0]);
  }

  /** Keep distinct retry keys for this file's OCR and local submissions without uploading it yet. */
  function selectFile(file?: File) {
    onSelect();
    setSubmission(file ? { file, localKey: crypto.randomUUID(), ocrKey: crypto.randomUUID() } : undefined);
    setAccepted(undefined);
    setError(null);
  }

  /** Send the form using the explicitly selected action and preserve the key when acceptance is uncertain. */
  async function upload(event: FormEvent, ocr = false) {
    event.preventDefault();
    if (!submission || inFlight.current) return;
    if (ocr && !real) return;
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
            if (!busy && !queue && event.dataTransfer.files.length) {
              form.current?.reset();
              selectFiles(event.dataTransfer.files);
            }
          }}>
          <FileIcon size={24} className="docs__dropzone-icon" />
          <span className="docs__dropzone-title">{t("docs.dropTitle")}</span>
          <span className="docs__dropzone-hint">{t("docs.dropHint")}</span>
          <input id="document-file" type="file" className="visually-hidden"
            accept={real ? undefined : ACCEPT_ATTRIBUTE} disabled={busy || !!queue} multiple={real}
            onChange={(event) => selectFiles(event.target.files)} />
        </label>
        {queue && <UploadQueue files={queue} onAccepted={onQueued} onClose={() => {
          form.current?.reset();
          setQueue(undefined);
        }} />}
        {submission && <div className="docs__selected">
          <span className="docs__selected-name" title={submission.file.name}>{submission.file.name}</span>
          <span className="muted small mono">{formatSize(submission.file.size)}</span>
        </div>}
        {queue ? null : <>
          {real && <p className="muted small">{t("hybrid.localFormats")}</p>}
          {workbook && <p id="upload-workbook-hint" className="docs__hint small">{t("documents.spreadsheetUploadHint")}</p>}
          <div className="docs__upload-actions">
            <button className="btn btn--primary" type="submit" value="local"
              disabled={!submission || busy || (real && !/\.(pdf|xlsx|csv)$/i.test(name))}>
              {t(real ? "documents.uploadDocumentLocally" : "documents.uploadDocument")}
            </button>
            {real && submission && <div className="docs__external">
              <p id="external-processing">{t("hybrid.consent", name)}</p>
              <button className="btn" type="button" value="ocr" disabled={busy}
                aria-describedby="external-processing" onClick={(e) => void upload(e, true)}>{t("documents.sendToOCR")}</button>
            </div>}
            {submission && !busy && <button type="button" className="btn btn--sm" onClick={() => {
              form.current?.reset();
              selectFile();
            }}>{t("docs.clear")}</button>}
          </div>
          {accepted && <div className="docs__alert docs__alert--ok" role="status">
            {t(accepted.ocr ? "docs.uploadAcceptedOcr" : "docs.uploadAcceptedLocal", accepted.name, accepted.id.slice(0, 8))}
          </div>}
          {error && <div className="docs__alert docs__alert--error" role="alert">{error}</div>}
        </>}
      </form>
    </section>
  );
}
