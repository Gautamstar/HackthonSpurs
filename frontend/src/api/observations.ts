import type { JobState } from "./types";

export interface ObservedLocation {
  kind: string; page?: number | null; sheet?: string | null; range?: string | null;
  row?: number | null; column?: number | null; fragment?: number | null; line?: number | null;
}
export interface ObservedEvidence { locator: ObservedLocation; excerpt: string; cellSource: string | null }
export interface ObservedField {
  field: string; literal: string | null; normalized: string | null; unit: string | null;
  status: string; evidence: ObservedEvidence[];
}
export interface ObservedRow {
  rowKey: string; kind: string; scopeKey: string | null; label: string | null;
  locator: ObservedLocation; fields: ObservedField[]; issues: string[];
  unavailableValue?: { label: string };
}
export interface ObservationPage {
  documentId: string; readingState: JobState; status: string; failureCode: string | null; mediaType: string;
  sendToOcr: boolean; originalDownloadAllowed: boolean; createdAt: string; projectionVersion: number;
  sourceFingerprint: string | null; readerVersion: string | null; issues: string[]; observedRows: number;
  rowCount: number; fieldCount: number; items: ObservedRow[]; nextCursor: string | null;
}
export interface RowSelection { documentId: string; rowKey: string; projectionVersion: number }

/** Form a bounded private read, optionally requiring the exact fingerprint on a tracker-supplied row. */
export function observationsUrl(documentId: string, version?: number, rowKey?: string, cursor?: string, sourceFingerprint?: string) {
  const query = new URLSearchParams({ limit: "10" });
  if (version !== undefined) query.set("projectionVersion", String(version));
  if (rowKey) {
    query.set("rowKey", rowKey);
    if (sourceFingerprint) query.set("sourceFingerprint", sourceFingerprint);
  }
  else if (cursor) query.set("cursor", cursor);
  return "/api/documents/" + encodeURIComponent(documentId) + "/observations?" + query;
}
