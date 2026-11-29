import type { MouseEvent } from "react";
import { ficheHref, isReceiptId } from "./receiptRoutes";

const limit = 128;
interface PageTrail { doc: string; at: string | null; prior: Array<string | null> }

/** Accept a bounded opaque observation cursor; only the server can validate its document and publication. */
export function ficheCursor(value: unknown) {
  return typeof value === "string" && /^[A-Za-z0-9_-]{32}$/.test(value) ? value : undefined;
}

/** Keep only our validated cursor trail when crossing through a row, source or reciprocal scope. */
export function currentFicheTrail(): PageTrail | undefined {
  const entry = history.state?.fichePages;
  if (!entry || !isReceiptId(entry.doc) || !(entry.at === null || ficheCursor(entry.at)) ||
      !Array.isArray(entry.prior) || entry.prior.length > limit ||
      !entry.prior.every((c: unknown, index: number) => (index === 0 && c === null) || !!ficheCursor(c))) return;
  return { doc: entry.doc, at: entry.at, prior: entry.prior };
}

/** Return known predecessors for this document and position; a fresh deep link has no invented previous page. */
export function visitedPages(id: string, cursor?: string) {
  const pages = currentFicheTrail();
  return pages?.doc === id && pages.at === (cursor ?? null) ? pages.prior : [];
}

/** Address a physical source page by its receipt and the actual opaque cursor returned by the server. */
export function pageHref(id: string, cursor?: string | null) {
  return ficheHref(id) + (cursor ? "?after=" + encodeURIComponent(cursor) : "");
}

/** Navigate to a known page with its own predecessors instead of guessing the preceding browser entry. */
export function changeFichePage(event: MouseEvent<HTMLAnchorElement>, id: string, to: string | null, prior: Array<string | null>) {
  if (event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
  event.preventDefault();
  history.pushState({ fichePages: { doc: id, at: to, prior: prior.slice(-limit) } }, "", pageHref(id, to));
  window.dispatchEvent(new HashChangeEvent("hashchange"));
}
