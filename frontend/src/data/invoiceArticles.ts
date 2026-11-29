import { getDirectoryPage, type DirectoryEntry, type DirectoryFilters, type DirectoryScope } from "../api/evidenceDirectory";
import type { ObservedField } from "../api/observations";
import { validCaseRow } from "../api/proofCases";
import { receiptLocation } from "./ficheSource";

/** Return one located, provisional identity field; duplicates or unresolved occurrences may not label an invoice. */
export function invoiceIdentity(fields: ObservedField[], name: string) {
  const [field, ...others] = fields.filter(value => value.field === name);
  const source = field?.evidence.length === 1 ? field.evidence[0].locator : undefined;
  if (!field || others.length || field.status !== "candidate" || !field.literal?.trim() || !field.normalized?.trim() ||
      source?.kind !== "page" || !receiptLocation(source) || !source.fragment || !source.line) return;
  return field;
}

/** Keep only cited invoice material lines; a matching filename or free-text mention is not evidence of an article. */
function isInvoiceArticle(row: DirectoryEntry) {
  return row.kind === "material" && row.readingState === "Completed" && !!row.rowKey && !!row.projectionVersion &&
    validCaseRow({ documentId: row.documentId, rowKey: row.rowKey, projectionVersion: row.projectionVersion }) &&
    invoiceIdentity(row.fields, "documentType")?.normalized === "supplier_invoice";
}

/** Read a bounded server page for the active filters, carrying its cursor even when all matches were non-invoices. */
export async function readInvoiceArticles(filters: DirectoryFilters, scope?: DirectoryScope, cursor?: string, signal?: AbortSignal) {
  const page = await getDirectoryPage("materials", { ...filters, q: filters.q || "supplier_invoice" }, scope, cursor, signal);
  return { ...page, items: page.items.filter(row => (!scope || row.documentId === scope.documentId) && isInvoiceArticle(row)) };
}
