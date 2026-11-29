import { useCallback } from "react";
import { getDirectoryPage, type DirectoryEntry, type DirectoryPage } from "../../api/evidenceDirectory";
import type { ObservationPage, ObservedField, ObservedLocation, RowSelection } from "../../api/observations";
import { validCaseRow } from "../../api/proofCases";
import { DEFAULT_DIRECTORY_FILTERS } from "../../data/directoryNavigation";
import { receiptLocation } from "../../data/ficheSource";
import { usePrivateQuery } from "../../data/usePrivateQuery";

export interface FicheInvoice {
  item: DirectoryEntry;
  number: string;
  citation: ObservedLocation;
  selection: RowSelection;
}

/** Return one located, provisional identity field; duplicates or unresolved occurrences may not label an invoice. */
function identity(fields: ObservedField[], name: string) {
  const [field, ...others] = fields.filter(value => value.field === name);
  const source = field?.evidence.length === 1 ? field.evidence[0].locator : undefined;
  if (!field || others.length || field.status !== "candidate" || !field.literal?.trim() || !field.normalized?.trim() ||
      source?.kind !== "page" || !receiptLocation(source) || !source.fragment || !source.line) return;
  return field;
}

/** Recognize only one published typed material of the same receipt/version, never raw text or a paged subset. */
function publishedInvoice(page: DirectoryPage, doc: ObservationPage): FicheInvoice | undefined {
  if (page.nextCursor !== null || page.items.length !== 1) return;
  const row = page.items[0];
  if (row.documentId !== doc.documentId || row.projectionVersion !== doc.projectionVersion || row.kind !== "material" ||
      row.readingState !== "Completed" || row.status !== doc.status || !row.rowKey || row.locator?.kind !== "page") return;
  const selection = { documentId: doc.documentId, rowKey: row.rowKey, projectionVersion: doc.projectionVersion };
  if (!validCaseRow(selection) || identity(row.fields, "documentType")?.normalized !== "supplier_invoice") return;
  const number = identity(row.fields, "invoiceNumber");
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
