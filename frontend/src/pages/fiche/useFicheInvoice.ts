import { useCallback } from "react";
import { getDirectoryPage, type DirectoryEntry, type DirectoryPage } from "../../api/evidenceDirectory";
import type { ObservationPage, ObservedLocation, RowSelection } from "../../api/observations";
import { validCaseRow } from "../../api/proofCases";
import { DEFAULT_DIRECTORY_FILTERS } from "../../data/directoryNavigation";
import { invoiceIdentity } from "../../data/invoiceArticles";
import { usePrivateQuery } from "../../data/usePrivateQuery";

export interface FicheInvoice {
  item: DirectoryEntry;
  number: string;
  citation: ObservedLocation;
  selection: RowSelection;
}

/** Recognize only one published typed material of the same receipt/version, never raw text or a paged subset. */
function publishedInvoice(page: DirectoryPage, doc: ObservationPage): FicheInvoice | undefined {
  if (page.nextCursor !== null || page.items.length !== 1) return;
  const row = page.items[0];
  if (row.documentId !== doc.documentId || row.projectionVersion !== doc.projectionVersion || row.kind !== "material" ||
      row.readingState !== "Completed" || row.status !== doc.status || !row.rowKey || row.locator?.kind !== "page") return;
  const selection = { documentId: doc.documentId, rowKey: row.rowKey, projectionVersion: doc.projectionVersion };
  if (!validCaseRow(selection) || invoiceIdentity(row.fields, "documentType")?.normalized !== "supplier_invoice") return;
  const number = invoiceIdentity(row.fields, "invoiceNumber");
  if (!number?.literal) return;
  return { item: row, number: number.literal, citation: number.evidence[0].locator, selection };
}

/** Inspect at most two materials for one terminal image or PDF overview; leave other titles and routes alone. */
export function useFicheInvoice(doc?: ObservationPage) {
  const active = doc && doc.readingState === "Completed" && (doc.status === "available" || doc.status === "partial") &&
    (doc.mediaType.startsWith("image/") || doc.mediaType === "application/pdf");
  const documentId = active ? doc.documentId : undefined;
  const version = active ? doc.projectionVersion : undefined;
  const read = useCallback((signal: AbortSignal) => documentId && version ?
    getDirectoryPage("materials", DEFAULT_DIRECTORY_FILTERS, { documentId }, undefined, signal, 2) :
    Promise.resolve(undefined), [documentId, version]);
  const { state } = usePrivateQuery(read);
  return { loading: !!active && state.kind === "loading",
    invoice: active && state.kind === "ready" && state.data ? publishedInvoice(state.data, doc) : undefined };
}
