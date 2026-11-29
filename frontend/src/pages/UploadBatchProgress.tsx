import { describeProblem } from "../api/client";
import { observationsUrl, type ObservationPage } from "../api/observations";
import { ficheHref } from "../data/receiptRoutes";
import { t } from "../i18n/messages";
import { decimal } from "../i18n/number";
import { usePrivateRead } from "./fiche/usePrivateRead";
import { type UploadEntry } from "./uploadBatch";

/** Poll only while the private reading or its projection has not reached a terminal state. */
function processing(page: Pick<ObservationPage, "status">) {
  return ["awaiting_reading", "awaiting_projection", "queued", "processing"].includes(page.status);
}

/** Map the reading state without treating an unknown publication as successful. */
function progressLabel(state: string | undefined) {
  switch (state) {
    case "available": return "demoUpload.readAvailable";
    case "partial": return "demoUpload.readPartial";
    case "unclassified": return "demoUpload.readUnclassified";
    case "unavailable": return "demoUpload.readUnavailable";
    case undefined:
    case "awaiting_reading":
    case "awaiting_projection":
    case "queued":
    case "processing": return "demoUpload.accepted";
    default: return "demoUpload.statusUnavailable";
  }
}

/** Display one accepted receipt's real processing status and a direct link to its business result. */
function ReceiptProgress({ receipt, busy }: { receipt: string; busy: boolean }) {
  const [path, parameters] = observationsUrl(receipt).split("?");
  const query = new URLSearchParams(parameters);
  query.set("limit", "1");
  const url = path + "?" + query;
  const read = usePrivateRead<Pick<ObservationPage, "status" | "failureCode">>(url, processing);
  const state = read.data?.status;
  return <>
    <span>{t(read.error ? "demoUpload.statusUnavailable" : progressLabel(state))}</span>
    {read.data?.failureCode && <span>{describeProblem(read.data.failureCode)}</span>}
    {read.error && <button type="button" className="btn btn--sm" disabled={busy} onClick={read.retry}>{t("directory.retry")}</button>}
    {!busy && <a href={ficheHref(receipt)}>{t("demoUpload.openResult")}</a>}
  </>;
}

/** Show a readable size using the current locale without exposing file bytes. */
function formatSize(bytes: number): string {
  if (bytes < 1024) return t("documentInspector.b", bytes);
  if (bytes < 1024 * 1024) return t("documentInspector.kB", decimal(bytes / 1024, 1));
  return t("documentInspector.mB", decimal(bytes / (1024 * 1024), 1));
}

/** Show each selected file's submission state without treating a network error as a confirmed rejection. */
export function UploadBatchProgress({ entries, busy, real }: { entries: UploadEntry[]; busy: boolean; real: boolean }) {
  if (!entries.length) return null;
  return <ul className="upload-batch__files" aria-label={t("demoUpload.fileList")}>
    {entries.map(({ file, state, key, route }) => <li className="docs__selected upload-batch__file" key={key}>
      <div id={`upload-route-${key}`}><span className="docs__selected-name" title={file.name}>{file.name}</span>
        <span className="muted small">{formatSize(file.size)}</span>
        {real && (route === "ocr" || route === "local") &&
          <span>{t(route === "ocr" ? "demoUpload.spurRoute" : "demoUpload.localRoute")}</span>}</div>
      <div role="status" className="upload-batch__state">
        {state.kind === "accepted" && real ? <ReceiptProgress receipt={state.receipt} busy={busy} /> :
          state.kind === "rejected" ? <span>{describeProblem(state.code)}</span> :
            <span>{t(state.kind === "sending" ? "demoUpload.sending" : state.kind === "uncertain" ?
              "documents.receiptNotConfirmedRetryThisSubmissionTo" : state.kind === "accepted" ?
                "demoUpload.accepted" : route === "convert" ? "demoUpload.convert" :
                  route === "unsupported" ? "demoUpload.unsupported" : "demoUpload.notSubmitted")}</span>}
      </div>
    </li>)}
  </ul>;
}
