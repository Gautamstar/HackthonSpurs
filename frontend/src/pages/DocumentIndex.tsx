import { t as msg } from "../i18n/messages";
import { useEffect, useState } from "react";
import { ApiError } from "../api/errors";
import { getIndexStatus } from "../api/search";
import type { DocumentIndexStatus } from "../api/types";
import { ProgressBar } from "../components/ProgressBar";

const PENDING = ["AwaitingReading", "Queued", "Processing"];

/** Describe each index state separately from the OCR outcome.
 * @param status - Latest durable index status for this receipt.
 */
function indexMessage(status: DocumentIndexStatus): string {
  switch (status.state) {
    case "AwaitingReading": return msg("documentIndex.waitingForOCRToPublishAReading");
    case "Queued": return msg("documentIndex.queuedForSemanticIndexing");
    case "Processing": return msg("documentIndex.indexingTheOCRTranscript");
    case "Completed": return msg("documentIndex.indexedExcerpts", status.chunkCount);
    case "Skipped": return msg("documentIndex.skippedNoReadableTextWasReturned");
    case "NotApplicable": return msg("documentIndex.onlySuccessfulSPURReadingsAreEligible");
    case "NotIndexed": return msg("documentIndex.thisReadingWasPublishedBeforeAutomaticIndexing");
    case "Failed": return msg("documentIndex.indexingFailedTheOCRReadingIsStill");
  }
}

/** Poll and show the index while keeping the reading independently available.
 * @param props - Component inputs.
 * @param props.id - Current receipt identifier.
 */
/** Map the durable index state to a bar: indeterminate while queued/processing, since the worker reports no fraction. */
function progress(status: DocumentIndexStatus): { percent: number | null; tone: "ok" | "accent" | "danger" | "muted" } {
  switch (status.state) {
    case "Completed": return { percent: 100, tone: "ok" };
    case "Failed": return { percent: 0, tone: "danger" };
    case "Skipped":
    case "NotIndexed": return { percent: 0, tone: "muted" };
    default: return { percent: null, tone: "accent" };
  }
}

export function DocumentIndex({ id }: { id: string }) {
  const [status, setStatus] = useState<DocumentIndexStatus>();
  const [unavailable, setUnavailable] = useState(false);
  useEffect(() => {
    const controller = new AbortController();
    const { signal } = controller;
    let timer: ReturnType<typeof setTimeout>;
    /** Check the index and poll only while scheduled or recovering from a temporary failure. */
    async function check() {
      try {
        const current = await getIndexStatus(id, signal);
        if (signal.aborted) return;
        setStatus(current);
        setUnavailable(false);
        if (PENDING.includes(current.state)) timer = setTimeout(check, 2000);
      } catch (error) {
        if (signal.aborted) return;
        setUnavailable(true);
        if (!(error instanceof ApiError) || error.problem.status >= 500) timer = setTimeout(check, 8000);
      }
    }
    void check();
    return () => { controller.abort(); clearTimeout(timer); };
  }, [id]);

  if (status?.state === "NotApplicable" || (!status && !unavailable)) return null;
  return (
    <div aria-live="polite">
      <h3>{msg("documentIndex.semanticIndex")}</h3>
      {unavailable ? <p>{msg("documentIndex.indexStatusIsCurrentlyUnavailable")}</p> : status && <p>{indexMessage(status)}</p>}
      {status && <ProgressBar {...progress(status)} label={msg("documentIndex.indexingProgress")} />}
      {status?.state === "Completed" && <a href={`#/search/${id}`}>{msg("documentIndex.searchThisDocument")}</a>}
    </div>
  );
}
