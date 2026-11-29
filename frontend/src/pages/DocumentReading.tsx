import { useNotice } from "../i18n/useNotice";
import { t as msg } from "../i18n/messages";
import { useEffect, useState } from "react";
import { api, ApiError, apiMode, describeProblem, type PublishedReading } from "../api/client";
import { getKnownBackendMessage } from "../api/backendMessages.generated";
import { getLanguage } from "../i18n/locale";
import { locationText, readingHref, type ReceiptLocator } from "../data/receiptRoutes";
import { containsCoordinate } from "../data/technicalCoordinate";
import { TechnicalCitation } from "./fiche/TechnicalCitation";
import { WorkbookReading } from "./WorkbookReading";
import { DocumentInspector } from "./DocumentInspector";
import { DocumentIndex } from "./DocumentIndex";
import type { DocumentStatus, ReadWarning } from "../api/types";

const STATE_KEYS = { Queued: "receipt.stateQueued", Processing: "receipt.stateProcessing",
  Failed: "receipt.stateFailed", Completed: "receipt.stateCompleted" } as const;

/** Translate documented states; an unrecognized wire value must not break the receipt view. */
function stateLabel(state: unknown): string {
  switch (state) {
    case "Queued": case "Processing": case "Completed": case "Failed":
      return msg(STATE_KEYS[state]);
    default: return msg("receipt.unknownState");
  }
}

/** Present warning's trusted code summary and preserve any distinct original evidence as plain text. */
function ReadingWarning({ warning }: { warning: ReadWarning }) {
  const summary = getKnownBackendMessage(warning.code, getLanguage());
  return <li><strong>{locationText(warning.locator)}</strong>: {summary ?? warning.message}
    {summary && warning.message && summary !== warning.message &&
      <span> · {msg("receipt.originalWarning")}: {warning.message}</span>}
  </li>;
}

/** Poll a receipt until terminal and show its reading or failure.
 * @param props - Component inputs.
 * @param props.id - Document receipt identifier.
 * @param props.canReindex - Whether the account can request new embeddings.
 * @param props.locator - Optional original page or exact native cell linked from evidence.
 */
export function DocumentReading({ id, locator, canReindex, onVerified }: {
  id: string; locator?: ReceiptLocator; canReindex: boolean; onVerified?: (id: string) => void;
}) {
  const [status, setStatus] = useState<DocumentStatus>();
  const [published, setPublished] = useState<PublishedReading>();
  const [showOriginal, setShowOriginal] = useState(false);
  const [inspect, setInspect] = useState(false);
  const [revision, setRevision] = useState(0);
  const [notice, setNotice] = useNotice();
  useEffect(() => {
    const controller = new AbortController();
    const { signal } = controller;
    let timer: ReturnType<typeof setTimeout>;
    let delay = 2000;
    /** Read status and fetch evidence only after completion; reschedule while pending. */
    async function check() {
      try {
        const current = await api.status(id, signal);
        if (signal.aborted) return;
        onVerified?.(id);
        setStatus(current);
        setNotice(null);
        if (current.state === "Failed") return;
        if (current.state === "Completed") {
          const reading = await api.result(id, signal);
          if (!signal.aborted) setPublished(reading);
          return;
        }
        delay = 2000;
      } catch (err) {
        if (signal.aborted) return;
        if (err instanceof ApiError && err.problem.code === "result_not_ready") {
          setNotice(() => describeProblem("result_not_ready"));
        } else if (err instanceof ApiError && err.problem.status < 500) {
          setNotice(() => describeProblem(err.problem.code));
          return;
        } else {
          setNotice(() => msg("documentReading.cannotReachTheAPIRetryingAutomatically"));
          delay = Math.min(delay * 2, 10000);
        }
      }
      timer = setTimeout(check, delay);
    }
    void check();
    return () => { controller.abort(); clearTimeout(timer); };
  }, [id, onVerified, setNotice]);

  const result = published?.reading;
  const sourceJson = published?.sourceJson;
  const page = locator?.kind === "page" ? locator.page : undefined;
  const missingLocator = result && locator && !containsCoordinate(result, locator);
  const qualified = new URLSearchParams(window.location.hash.split("?")[1]).has("fragment");
  useEffect(() => {
    if (!page || !result || qualified) return;
    const target = document.getElementById("ocr-transcript-page-" + page) ??
      document.getElementById("reading-page-" + page);
    target?.focus();
  }, [page, qualified, result]);

  return (
    <section className="panel">
      <h2>{msg("documentReading.documentReceipt")}</h2>
      <p>{msg("documentReading.keepThisLinkToCheckTheSame")} <a href={readingHref(id)}>{id}</a></p>
      <div role="status">
        {status && <p>{stateLabel(status.state)} {msg("documentReading.attempt")} {status.attempt}</p>}
        {status?.state === "Failed" && <p>{describeProblem(status.failureCode ?? "processing_failed")} ({status.failureCode})</p>}
        {notice && <p>{notice}</p>}
      </div>
      {result && locator && !missingLocator && <TechnicalCitation id={id} locator={locator} result={result} />}
      {apiMode === "http" && <><DocumentIndex key={revision} id={id} />
        <button type="button" className="btn" aria-expanded={inspect} onClick={() => setInspect(!inspect)}>{msg("documentReading.inspectIndexExcerpts")}</button>
        {inspect && <DocumentInspector id={id} canReindex={canReindex} onClose={() => setInspect(false)}
          onReindexed={() => setRevision((r) => r + 1)} />}
      </>}
      {result && <>
        <h3>{msg("documentReading.reading")} {result.readerVersion}</h3>
        {sourceJson !== undefined && <>
          <button type="button" className="btn" aria-expanded={showOriginal} aria-controls="document-original-json"
            onClick={() => setShowOriginal((open) => !open)}>
            {msg(showOriginal ? "documentReading.hideOriginalJson" : "documentReading.viewOriginalJson")}
          </button>
          <pre id="document-original-json" className="docs__original-json" role="region" tabIndex={0}
            aria-label={msg("documentReading.originalJson")} hidden={!showOriginal}>
            {showOriginal && <code>{sourceJson}</code>}
          </pre>
        </>}
        {result.warnings.length > 0 && <><h3>{msg("documentReading.readingWarnings")}</h3><ul>{result.warnings.map((w, i) =>
          <ReadingWarning key={i} warning={w} />)}</ul></>}
        {!result.fragments.length && <p>{msg("documentReading.noReadableFragmentsWereReturned")}</p>}
        {missingLocator && <p role="alert">{msg("receiptReview.locatorMissing", locationText(locator))}</p>}
        {result.workbook ? <WorkbookReading sheets={result.workbook.sheets} fragments={result.fragments}
          target={locator?.kind === "cells" ? locator : undefined} /> : result.fragments.map((f, i) => result.readerVersion.startsWith("spur/1:") && f.method === "ocr"
          ? <div key={i}>
            <label htmlFor={"ocr-transcript-page-" + (f.locator.kind === "page" ? f.locator.page : i)}><strong>{msg("documentReading.oCRTranscript")}</strong> · {locationText(f.locator)}</label>
            <textarea id={"ocr-transcript-page-" + (f.locator.kind === "page" ? f.locator.page : i)} readOnly rows={8} value={f.text}
              style={{ width: "100%", boxSizing: "border-box" }} />
          </div>
          : <p key={i} id={f.locator.kind === "page" ? "reading-page-" + f.locator.page : undefined}
            tabIndex={f.locator.kind === "page" ? -1 : undefined}>
            <strong>{locationText(f.locator)}</strong> ({f.method}): {f.text}
          </p>)}
      </>}
    </section>
  );
}
