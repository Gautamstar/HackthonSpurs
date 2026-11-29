import { getDirectoryPage, type DirectoryCollection, type DirectoryEntry } from "../api/evidenceDirectory";
import { DEFAULT_DIRECTORY_FILTERS } from "./directoryNavigation";
import { isReceiptId } from "./receiptRoutes";
import type { TrackerSelection } from "./trackerAddress";

export const dashboardPageSize = 6;

/** Read one bounded catalog page for the authorized dashboard, without walking opaque cursors. */
function readSample(collection: DirectoryCollection) {
  return async (signal: AbortSignal) => {
    const page = await getDirectoryPage(collection, DEFAULT_DIRECTORY_FILTERS,
      undefined, undefined, signal, dashboardPageSize);
    if (!page || !Array.isArray(page.items) || page.items.length > dashboardPageSize ||
      !(page.nextCursor === null || typeof page.nextCursor === "string" && page.nextCursor.length > 0))
      throw new Error("Invalid dashboard catalog page");
    return page;
  };
}

export const readDashboardProducts = readSample("products");
export const readDashboardMaterials = readSample("materials");
export const readDashboardCertificates = readSample("certificates");
export const readDashboardExceptions = readSample("exceptions");

/** Prefer the product and revision keys published for this exact native BOM scope, not a title or inferred value. */
function exactField(fields: DirectoryEntry["fields"], name: string) {
  const values = new Set(fields.filter(field => field.field === name && field.status === "candidate" && field.normalized)
    .map(field => field.normalized!));
  return values.size === 1 ? [...values][0] : undefined;
}

/** Return only unambiguous selectable tracker identities; duplicate physical scopes cannot share a selection. */
export function dashboardChoices(entries: DirectoryEntry[]) {
  const choice = entries.flatMap(entry => {
    const productKey = exactField(entry.fields, "productId");
    const revision = exactField(entry.fields, "revision");
    return entry.kind === "product_revision" && entry.scopeKey && isReceiptId(entry.documentId) &&
      entry.mediaType === "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" && productKey && revision
      ? [{ entry, selection: { bomReceiptId: entry.documentId, productKey, revision } satisfies TrackerSelection }] : [];
  });
  return choice.filter(({ selection }) =>
    choice.filter(item => item.selection.bomReceiptId === selection.bomReceiptId &&
      item.selection.productKey === selection.productKey && item.selection.revision === selection.revision).length === 1);
}
