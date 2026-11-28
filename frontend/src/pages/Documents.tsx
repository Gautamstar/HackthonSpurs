import { useNotice } from "../i18n/useNotice";
import { t as msg } from "../i18n/messages";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { api, ApiError, apiMode, describeProblem } from "../api/client";
import { ACCEPT_ATTRIBUTE } from "../api/types";
import { registerDocument } from "../data/intake/store";
import { isReceiptId, readingHref, receiptHref, type ReceiptLocator } from "../data/receiptRoutes";
import { SemanticSearchPanel } from "./SemanticSearchPanel";
import { DocumentReading } from "./DocumentReading";

/** Submit a selected file for OCR or local intake, then show its receipt.
 * @param props - Component inputs.
 * @param props.documentId - Receipt from the route, empty before upload.
 * @param props.locator - Optional original page or native cell linked from evidence.
 * @param props.canUpload - Whether the current account may submit files.
 */
export function Documents({ documentId, locator, canUpload, rememberReceipt }: {
  documentId: string; locator?: ReceiptLocator; canUpload: boolean; rememberReceipt: (receipt: string) => void;
}) {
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
      if (apiMode === "mock") registerDocument(id, submission.file.name);
      if (!mounted.current) return;
      if (apiMode === "http") rememberReceipt(id);
      window.location.hash = readingHref(id);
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
      if (mounted.current) setBusy(false);
    }
  }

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
      {documentId && (isReceiptId(documentId)
        ? <>
          <p><a href={receiptHref("review", documentId)}>{msg(apiMode === "http" ? "receiptReview.openReview" : "intake.reviewYourUploads")}</a></p>
          <DocumentReading key={documentId} id={documentId} locator={locator} canReindex={canUpload}
            onVerified={apiMode === "http" ? rememberReceipt : undefined} />
        </>
        : <p role="alert">{msg("documents.invalidDocumentLink")}</p>)}
    </section>
  );
}
