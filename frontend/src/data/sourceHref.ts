import type { SourceRef } from "./types";

/** Link an uploaded source to its receipt and page, and any other source to the review view. */
export function sourceHref(s: SourceRef) {
  if (!s.documentId) return "#/review";
  const page = s.where.match(/^p\.(\d+)$/)?.[1];
  return `#/documents/${encodeURIComponent(s.documentId)}${page ? `/page/${page}` : ""}`;
}
