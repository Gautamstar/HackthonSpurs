import { citedReadingHref, isReceiptId, parseReadingLocator } from "./receiptRoutes";
import type { SourceRef } from "./types";

/** Open a verified receipt reading at the named page or use the workspace review for a non-receipt source. */
export function sourceHref(s: SourceRef) {
  if (!s.documentId || !isReceiptId(s.documentId)) return "#/review";
  const page = s.where.match(/^p\.(\d+)$/)?.[1];
  return citedReadingHref(s.documentId, page ? parseReadingLocator("page", page, "") : undefined, s.quote);
}
