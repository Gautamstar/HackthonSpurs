import { getJson, toProblem } from "./client";
import { ApiError } from "./errors";
import { workspaceFetch } from "./workspaceFetch";
import type {
  DocumentDetailView,
  DocumentIndexStatus,
  HsCodeSuggestionResponse,
  Receipt,
  SearchStats,
  SemanticSearchResponse,
} from "./types";

/** Read the durable index state without initiating any work.
 * @param id - Document receipt identifier.
 * @param signal - Cancellation for a view that is being closed.
 */
export function getIndexStatus(id: string, signal?: AbortSignal): Promise<DocumentIndexStatus> {
  return getJson(`/api/documents/${encodeURIComponent(id)}/index-status`, signal);
}

/** Read compatible index counts without contacting the provider.
 * @param signal - Optional cancellation for the active view.
 */
export function getSearchStats(signal?: AbortSignal): Promise<SearchStats> {
  return getJson("/api/search/stats", signal);
}

/** Search the stored OCR excerpts only when explicitly submitted.
 * @param query - User-entered search text.
 * @param documentId - Optional scope for the search.
 * @param topK - Maximum number of ranked excerpts requested.
 * @param signal - Cancellation for a view that is being closed.
 */
export async function semanticSearch(query: string, documentId: string, topK: number, signal?: AbortSignal): Promise<SemanticSearchResponse> {
  const response = await workspaceFetch("/api/search", {
    method: "POST",
    signal,
    headers: { "Content-Type": "application/json", Accept: "application/json" },
    body: JSON.stringify({ query, topK, documentId: documentId || undefined }),
  });
  if (!response.ok) throw new ApiError(await toProblem(response));
  return (await response.json()) as SemanticSearchResponse;
}

/** Read the stored index excerpts for receipt id, cancelled by signal on navigation. */
export function getDocumentDetail(id: string, signal?: AbortSignal): Promise<DocumentDetailView> {
  return getJson(`/api/documents/${encodeURIComponent(id)}/chunks`, signal);
}

/** Queue embeddings from the existing transcript for receipt id; never uploads the original. */
export async function reindexDocument(id: string) {
  const response = await workspaceFetch(`/api/documents/${encodeURIComponent(id)}/reindex`, { method: "POST" });
  if (!response.ok) throw new ApiError(await toProblem(response));
}

const MEDIA_BY_EXT: Record<string, string> = {
  csv: "text/csv",
  txt: "text/plain",
  pdf: "application/pdf",
  docx: "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
  xlsx: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
  pptx: "application/vnd.openxmlformats-officedocument.presentationml.presentation",
  png: "image/png",
  jpg: "image/jpeg",
  jpeg: "image/jpeg",
};

/** Upload a document to POST /api/documents (using SPUR OCR when enabled on the server, falling back to local storage). */
export async function uploadAndIndexDocument(file: File): Promise<{ receipt: Receipt; ocrRequested: boolean }> {
  const ext = file.name.split(".").pop()?.toLowerCase() ?? "";
  const mediaType = MEDIA_BY_EXT[ext] ?? file.type;
  const normalized = mediaType && mediaType !== file.type ? file.slice(0, file.size, mediaType) : file;

  const submit = async (spur: boolean) => {
    const form = new FormData();
    form.append("file", normalized, file.name);
    return workspaceFetch("/api/documents", {
      method: "POST",
      headers: { "Idempotency-Key": crypto.randomUUID(), ...(spur ? { "X-OCR-Provider": "spur" } : {}) },
      body: form,
    });
  };

  let res = await submit(true);
  let ocrRequested = true;
  if (res.status === 409 || res.status === 400 || res.status === 503) {
    const problem = await toProblem(res);
    if (problem.code === "ocr_disabled") {
      ocrRequested = false;
      res = await submit(false);
    } else {
      throw new ApiError(problem);
    }
  }
  if (res.status !== 202) throw new ApiError(await toProblem(res));
  const receipt = (await res.json()) as Receipt;
  return { receipt, ocrRequested };
}

export async function suggestHsCodes(
  productId: string,
  productName?: string,
  query?: string,
  language?: "en" | "fr" | "es",
): Promise<HsCodeSuggestionResponse> {
  const res = await workspaceFetch("/api/hs-codes/suggest", {
    method: "POST",
    headers: { "Content-Type": "application/json", Accept: "application/json" },
    body: JSON.stringify({
      productId,
      productName: productName || undefined,
      query: query || undefined,
      language: language || undefined,
      topK: 8,
    }),
  });
  if (!res.ok) throw new ApiError(await toProblem(res));
  return (await res.json()) as HsCodeSuggestionResponse;
}
