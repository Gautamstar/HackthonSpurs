import type { SourceRef } from "./types";

/** Longest cited text carried in a link; longer quotes are cut, and the start still finds the line. */
const MAX_QUOTE = 200;

/** Link an uploaded source to its receipt and page, and any other source to the review view. */
export function sourceHref(s: SourceRef) {
  if (!s.documentId) return "#/review";
  const page = s.where.match(/^p\.(\d+)$/)?.[1];
  // The quote stays in the address fragment, which the browser never sends to the server.
  const quote = s.quote?.trim().slice(0, MAX_QUOTE);
  return `#/documents/${encodeURIComponent(s.documentId)}${page ? `/page/${page}` : ""}` +
    (quote ? "?" + new URLSearchParams({ quote }) : "");
}
