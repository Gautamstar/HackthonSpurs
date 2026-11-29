import { getJson } from "./client";
import type { JobState } from "./types";

export interface DocumentInventoryItem {
  id: string;
  state: JobState;
  mediaType: string;
  createdAt: string;
  sendToOcr: boolean;
}

export interface DocumentInventoryPage {
  items: DocumentInventoryItem[];
  nextOffset: number | null;
  nextCursor: string | null;
}

/** Read one summary-only page, using the server's opaque key after the first page. */
export function getDocumentInventory(cursor?: string, signal?: AbortSignal) {
  const query = cursor ? "?" + new URLSearchParams({ cursor }) : "";
  return getJson<DocumentInventoryPage>("/api/documents" + query, signal);
}
