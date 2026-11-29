import type { ProductSource } from "../api/productLines";
import type { ReviewSummary } from "../api/reviews";
import { reviewedValue } from "./reviews";

export interface ReviewedProductRow {
  key: string;
  coordinate: { kind: "cells"; sheet: string; headerRow: number; firstColumn: number; row: number } |
    { kind: "page"; page: number; fragment: number; header: number; row: number; geometry?: boolean };
  fields: ReviewSummary[];
  source: ProductSource;
}

/** Read a bounded cell coordinate or verified OCR row; never group evidence by page alone. */
function coordinate(item: ReviewSummary): ReviewedProductRow["coordinate"] | undefined {
  const context = item.source.rowContext;
  if (context) {
    return { kind: "page", page: context.page, fragment: context.fragmentOrdinal, header: context.headerLine, row: context.rowLine, geometry: context.geometry };
  }
  if (item.workbookRow) return { kind: "cells", ...item.workbookRow };
}

/** Group approved current assertion heads by their original row, preserving every selected assertion and version. */
export function groupProductRows(receipt: string, items: ReviewSummary[], workbookOnly: boolean) {
  const groups = new Map<string, ReviewedProductRow>();
  for (const item of items) {
    if (!reviewedValue(item)) continue;
    const at = coordinate(item);
    if (!at || (workbookOnly && at.kind !== "cells")) continue;
    const key = JSON.stringify(at);
    const group = groups.get(key) ?? { key, coordinate: at, fields: [], source: { documentId: receipt, assertions: [] } };
    group.fields.push(item);
    group.source.assertions.push({ assertionId: item.assertionId, version: item.version });
    groups.set(key, group);
  }
  return [...groups.values()];
}
