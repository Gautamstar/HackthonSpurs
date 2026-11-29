import { useEffect, useState } from "react";
import { api, describeProblem } from "../api/client";
import { t as msg, type MessageKey } from "../i18n/messages";

/** Failures a person can act on, each with a plain next step. Other codes keep the server's wording. */
const NEXT_STEP: Record<string, MessageKey> = {
  ocr_page_over_budget: "failure.tooDetailed",
  ocr_json_over_budget: "failure.tooDetailed",
  image_too_large: "failure.tooDetailed",
  file_too_large: "failure.tooBig",
  too_many_pages: "failure.tooManyPages",
  document_not_renderable: "failure.notRenderable",
  unsupported_document: "failure.notRenderable",
  no_readable_text: "failure.noText",
  reader_timeout: "failure.tryAgain",
  reader_unavailable: "failure.tryAgain",
  renderer_unavailable: "failure.tryAgain",
  document_timeout: "failure.tryAgain",
  workbook_unreadable: "failure.workbook",
  workbook_over_budget: "failure.workbook",
};

/** Explain a failed reading in plain words: what happened, then what to do about it. */
export function FailureText({ code }: { code?: string }) {
  const key = code ?? "processing_failed";
  const next = NEXT_STEP[key];
  return (
    <span className="failure-reason">
      {describeProblem(key)}
      {next ? <> <strong>{msg(next)}</strong></> : null}
    </span>
  );
}

/** Look up why one receipt failed. The inventory lists states only, so the reason is read per row. */
export function FailureReason({ id }: { id: string }) {
  const [code, setCode] = useState<string>();
  useEffect(() => {
    const controller = new AbortController();
    void api.status(id, controller.signal)
      .then((s) => setCode(s.failureCode ?? "processing_failed"))
      .catch(() => { /* The row still says Failed. */ });
    return () => controller.abort();
  }, [id]);
  return code ? <small className="failure-reason__row"><FailureText code={code} /></small> : null;
}
