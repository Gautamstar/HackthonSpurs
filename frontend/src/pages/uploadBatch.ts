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
  key: string;
  route: UploadMode | "convert" | "unsupported";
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

/** Prepare a bounded batch; each distinct file keeps its announced route and one retry key. */
export function prepareBatch(files: File[], real: boolean, localOnly = false): UploadBatch {
  const seen = new Set<string>();
  const entries: UploadEntry[] = [];
  let duplicated = 0;
  let omitted = 0;
  for (const file of files) {
    const key = selectionKey(file);
    if (seen.has(key)) { duplicated++; continue; }
    if (entries.length >= (real ? uploadBatchLimit : 1)) { omitted++; continue; }
    seen.add(key);
    entries.push({ file, key: crypto.randomUUID(), route: uploadRoute(file, real, localOnly), state: { kind: "ready" } });
  }
  return { entries, duplicated, omitted };
}

/** Choose how the named file can be processed; mock sessions never request a provider. */
function uploadRoute(file: File, real: boolean, localOnly: boolean): UploadEntry["route"] {
  if (/\.xls$/i.test(file.name)) return "convert";
  if (/\.(xlsx|csv)$/i.test(file.name)) return "local";
  if (localOnly) return /\.pdf$/i.test(file.name) ? "local" : "unsupported";
  if (!real && /\.pdf$/i.test(file.name)) return "local";
  if (real && /\.(pdf|png|jpe?g)$/i.test(file.name)) return "ocr";
  return "unsupported";
}

/** Return only sendable entries, retaining their original route and key on retry. */
export function eligibleUploads(batch: UploadBatch) {
  return batch.entries.filter((entry): entry is UploadEntry & { route: UploadMode } =>
    (entry.route === "local" || entry.route === "ocr") && (entry.state.kind === "ready" ||
      entry.state.kind === "uncertain" || entry.state.kind === "rejected" && entry.state.code === "ocr_disabled"));
}

/** Keep a definite API refusal distinct from an acknowledgement that might have been lost. */
export function failedUpload(error: unknown, mode: UploadMode): UploadState {
  return error instanceof ApiError && error.problem.status >= 400 && error.problem.status < 500 ?
    { kind: "rejected", code: error.problem.code, mode } : { kind: "uncertain", mode };
}
