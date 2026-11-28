import { useNotice } from "../i18n/useNotice";
import { t as msg } from "../i18n/messages";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { api, ApiError, apiMode, describeProblem } from "../api/client";
import { ACCEPT_ATTRIBUTE } from "../api/types";
import { registerDocument } from "../data/intake/store";
import { SemanticSearchPanel } from "./SemanticSearchPanel";
import { DocumentReading } from "./DocumentReading";
import { SemanticSearchPanel } from "./SemanticSearchPanel";
import { StorageBucketPanel } from "./StorageBucketPanel";
import "../styles/ui.css";
import "./Documents.css";

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

/** Upload, inspect, and semantically search workspace documents. */
export function Documents({ documentId, page, canUpload }: { documentId: string; page?: number; canUpload: boolean }) {
  const [submission, setSubmission] = useState<{ file: File; localKey: string; ocrKey: string }>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useNotice();
  const mounted = useRef(false);
  const form = useRef<HTMLFormElement>(null);
  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; };
  }, []);

  /** Select a file without transmitting it and retain independent keys for each submission mode. */
  function selectFile(file?: File) {
    if (documentId) window.location.hash = "/documents";
    setSubmission(file ? { file, localKey: crypto.randomUUID(), ocrKey: crypto.randomUUID() } : undefined);
    setError(null);
  }

  /** Submit the selected file and navigate to its receipt without losing the retry key on network failure.
   * @param event - Upload form submission.
   */
  async function upload(event: FormEvent) {
    event.preventDefault();
    if (!canUpload || !submission || busy) return;
    const sender = (event.nativeEvent as SubmitEvent).submitter;
    const ocr = apiMode === "http" && (!(sender instanceof HTMLButtonElement) || sender.value !== "local");
    setBusy(true);
    setError(null);
    try {
      const { id } = await api.upload(submission.file, ocr ? submission.ocrKey : submission.localKey, ocr);
      registerDocument(id, submission.file.name);
      if (!mounted.current) return;
      window.location.hash = "/documents/" + encodeURIComponent(id);
      setSubmission(undefined);
      form.current?.reset();
    } catch (err) {
      if (!mounted.current) return;
      if (err instanceof ApiError && err.problem.code === "ocr_disabled") {
        setError(() => describeProblem(err.problem.code));
      } else if (err instanceof ApiError && err.problem.status >= 400 && err.problem.status < 500) {
        setError(() => describeProblem(err.problem.code));
        setSubmission(undefined);
        form.current?.reset();
      } else {
        setError(() => msg("documents.receiptNotConfirmedRetryThisSubmissionTo"));
      }
    } finally {
      setUploading(false);
    }
  }

  const validDocId = /^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i.test(documentId);

  return (
    <section className="docs">
      <h1>{msg("documents.documents")}</h1>
      <p className="notice">{!canUpload
        ? msg("documents.readOnlyAccessOpenAReceiptLink")
        : apiMode === "http"
          ? msg("documents.localAPIUploadsAreSavedPrivatelySend")
          : msg("documents.mockModeResultsAreInventedKeptIn")}</p>
      {apiMode === "http" && <SemanticSearchPanel />}
      {canUpload && <form className="panel" onSubmit={upload} ref={form}>
        <div className="docs__dropzone" onDragOver={(e) => e.preventDefault()} onDrop={(e) => {
          e.preventDefault();
          if (!busy && e.dataTransfer.files.length === 1) {
            form.current?.reset();
            selectFile(e.dataTransfer.files[0]);
          }
        }}>
          <label htmlFor="document-file">{msg("documents.selectADocument")}</label>
          <input id="document-file" type="file" accept={apiMode === "http" ? undefined : ACCEPT_ATTRIBUTE} disabled={busy}
            onChange={(e) => selectFile(e.target.files?.[0])} />
          <span>{submission?.file.name ?? msg("documents.orDropOneFileHere")}</span>
        </div>
        {apiMode === "http" && <>
          <p>{msg("documents.pDFDOCXXLSXPPTXUTF8TXT")}</p>
          <button type="submit" className="btn btn--primary" value="ocr" disabled={!submission || busy}>
            {busy ? msg("documents.uploading") : msg("documents.sendToOCR")}
          </button>
        </>}
        {(apiMode !== "http" || !submission || /\.(pdf|xlsx|csv)$/i.test(submission.file.name)) &&
          <button type="submit" className="btn" value="local" disabled={!submission || busy}>
            {apiMode === "http" ? msg("documents.uploadDocumentLocally") : msg("documents.uploadDocument")}
          </button>}
        {error && <p role="alert">{error}</p>}
      </form>}
      {documentId && (/^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i.test(documentId)
        ? <>
          <p><a href={"#/review/" + documentId}>{msg("intake.reviewYourUploads")}</a></p>
          <DocumentReading key={documentId} id={documentId} page={page} canReindex={canUpload} />
        </>
        : <p role="alert">{msg("documents.invalidDocumentLink")}</p>)}
    </section>
  );
}
