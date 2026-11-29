import { ApiError } from "../api/errors";

export type UploadMode = "local" | "ocr";

type UploadState =
  | { kind: "ready" }
  | { kind: "sending"; mode: UploadMode }
  | { kind: "accepted"; receipt: string; mode: UploadMode }
  | { kind: "uncertain"; mode: UploadMode }
  | { kind: "rejected"; code: string; mode: UploadMode };

export interface UploadEntry {
  file: File;
  localKey: string;
  ocrKey: string;
  state: UploadState;
}

export interface UploadBatch {
  entries: UploadEntry[];
  duplicated: number;
  omitted: number;
}

export const uploadBatchLimit = 10;
export const emptyBatch: UploadBatch = { entries: [], duplicated: 0, omitted: 0 };

/** Identify repeated selections using browser metadata, not a claim about file content. */
function selectionKey(file: File) {
  return JSON.stringify([file.name, file.size, file.lastModified, file.type]);
}

/** Prepare a bounded batch; each distinct file owns separate local and OCR operation keys. */
export function prepareBatch(files: File[], real: boolean): UploadBatch {
  const seen = new Set<string>();
  const entries: UploadEntry[] = [];
  let duplicated = 0;
  let omitted = 0;
  for (const file of files) {
    const key = selectionKey(file);
    if (seen.has(key)) { duplicated++; continue; }
    if (entries.length >= (real ? uploadBatchLimit : 1)) { omitted++; continue; }
    seen.add(key);
    entries.push({ file, localKey: crypto.randomUUID(), ocrKey: crypto.randomUUID(), state: { kind: "ready" } });
  }
  return { entries, duplicated, omitted };
}

/** Check transport support only; the API still checks the submitted original bytes. */
export function supportsUpload(file: File, mode: UploadMode, real: boolean, multiple: boolean) {
  if (!real) return mode === "local";
  if (mode === "local") return /\.(pdf|xlsx|csv)$/i.test(file.name);
  return multiple ? /\.(png|jpe?g)$/i.test(file.name) : /\.(pdf|xlsx|csv|png|jpe?g|docx|txt|pptx)$/i.test(file.name);
}

/** Derive the next explicit submission, never changing the mode of an operation whose receipt is uncertain. */
export function eligibleUploads(batch: UploadBatch, mode: UploadMode, real: boolean) {
  return batch.entries.filter(({ file, state }) => {
    const canSend = state.kind === "ready" || state.kind === "uncertain" && state.mode === mode ||
      state.kind === "rejected" && state.mode === mode && state.code === "ocr_disabled";
    return canSend && supportsUpload(file, mode, real, batch.entries.length > 1);
  });
}

/** Keep a definite API refusal distinct from an acknowledgement that might have been lost. */
export function failedUpload(error: unknown, mode: UploadMode): UploadState {
  return error instanceof ApiError && error.problem.status >= 400 && error.problem.status < 500 ?
    { kind: "rejected", code: error.problem.code, mode } : { kind: "uncertain", mode };
}
