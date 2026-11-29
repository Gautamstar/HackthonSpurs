import { useRef, useState } from "react";
import { api, ApiError, describeProblem } from "../api/client";
import { t } from "../i18n/messages";
import { formatSize } from "./fileSize";

type Mode = "" | "local" | "ocr";
type Status = "waiting" | "sending" | "accepted" | "failed" | "uncertain";

interface Row {
  file: File;
  mode: Mode;
  /** One retry key per file and mode, so resending after an uncertain answer cannot create a duplicate. */
  keys: { local: string; ocr: string };
  status: Status;
  id?: string;
  error?: string;
}

/** Spreadsheets and CSV read locally by default, images can only be read by OCR, and a PDF needs a person's choice. */
function defaultMode(name: string): Mode {
  if (/\.(xlsx|csv)$/i.test(name)) return "local";
  if (/\.(png|jpe?g)$/i.test(name)) return "ocr";
  return "";
}

/** Only PDF, XLSX and CSV have a local reader; everything else must be sent to OCR. */
const canReadLocally = (name: string) => /\.(pdf|xlsx|csv)$/i.test(name);

/** Upload several files one after another, each with its own explicit local or OCR decision and receipt. */
export function UploadQueue({ files, onAccepted, onClose }: {
  files: File[];
  /** Called once per durable receipt, so the workspace can remember it. */
  onAccepted: (id: string) => void;
  onClose: () => void;
}) {
  const [rows, setRows] = useState<Row[]>(() => files.map((file) => ({
    file, mode: defaultMode(file.name), status: "waiting",
    keys: { local: crypto.randomUUID(), ocr: crypto.randomUUID() },
  })));
  const [busy, setBusy] = useState(false);
  const running = useRef(false);

  const update = (index: number, change: Partial<Row>) =>
    setRows((current) => current.map((row, i) => (i === index ? { ...row, ...change } : row)));

  const pending = rows.filter((r) => r.status !== "accepted" && r.status !== "failed");
  const undecided = pending.some((r) => !r.mode);
  const accepted = rows.filter((r) => r.status === "accepted").length;

  /** Send every row that still needs sending, in order. A failure stops only its own row. */
  async function sendAll() {
    if (running.current || undecided) return;
    running.current = true;
    setBusy(true);
    for (const [index, row] of rows.entries()) {
      if (row.status === "accepted" || row.status === "failed" || !row.mode) continue;
      update(index, { status: "sending", error: undefined });
      try {
        const ocr = row.mode === "ocr";
        const { id } = await api.upload(row.file, ocr ? row.keys.ocr : row.keys.local, ocr);
        update(index, { status: "accepted", id });
        onAccepted(id);
      } catch (reason) {
        // A clear refusal is final; anything else may have been stored, so the same key is kept for a retry.
        const refused = reason instanceof ApiError && reason.problem.status >= 400 && reason.problem.status < 500;
        update(index, refused
          ? { status: "failed", error: describeProblem((reason as ApiError).problem.code) }
          : { status: "uncertain", error: t("documents.receiptNotConfirmedRetryThisSubmissionTo") });
      }
    }
    running.current = false;
    setBusy(false);
  }

  return (
    <div className="queue">
      <p className="queue__title"><strong>{t("queue.title", rows.length)}</strong></p>
      <p id="queue-consent" className="muted small">{t("queue.consent")}</p>
      <ul className="queue__list">
        {rows.map((row, index) => (
          <li key={row.keys.local} className={`queue__row queue__row--${row.status}`}>
            <span className="queue__name" title={row.file.name}>{row.file.name}</span>
            <span className="muted small mono">{formatSize(row.file.size)}</span>
            {row.status === "accepted" || row.status === "sending" ? (
              <span className="queue__mode small">{t(row.mode === "ocr" ? "queue.ocr" : "queue.local")}</span>
            ) : (
              <select className="queue__select" value={row.mode} disabled={busy || row.status === "failed"}
                aria-label={t("queue.choose") + ": " + row.file.name} aria-describedby="queue-consent"
                onChange={(e) => update(index, { mode: e.target.value as Mode })}>
                <option value="">{t("queue.choose")}</option>
                <option value="local" disabled={!canReadLocally(row.file.name)}>{t("queue.local")}</option>
                <option value="ocr">{t("queue.ocr")}</option>
              </select>
            )}
            <span className={`queue__status small queue__status--${row.status}`} role="status">
              {row.status === "accepted" ? t("queue.accepted", row.id!.slice(0, 8))
                : row.status === "sending" ? t("queue.sending")
                  : row.error ?? t("queue.waiting")}
            </span>
          </li>
        ))}
      </ul>
      {undecided && !busy ? <p className="docs__hint small">{t("queue.needChoice")}</p> : null}
      <div className="docs__upload-actions">
        {pending.length ? (
          <button className="btn btn--primary" type="button" disabled={busy || undecided}
            aria-describedby="queue-consent" onClick={() => void sendAll()}>
            {busy ? t("queue.sending") : t("queue.send", pending.length)}
          </button>
        ) : null}
        {undecided && !busy ? (
          <button className="btn" type="button" aria-describedby="queue-consent" onClick={() => setRows((current) =>
            current.map((r) => (r.mode ? r : { ...r, mode: "ocr" })))}>{t("queue.restOcr")}</button>
        ) : null}
        {!busy ? <button type="button" className="btn btn--sm" onClick={onClose}>{t(pending.length ? "docs.clear" : "queue.close")}</button> : null}
      </div>
      {accepted ? <div className="docs__alert docs__alert--ok" role="status">{t("queue.done", accepted, rows.length)}</div> : null}
    </div>
  );
}
