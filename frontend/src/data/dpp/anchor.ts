import type { ObservedRow } from "../../api/observations";
import type { Product } from "./model";

export interface PassportAnchor { documentId: string; sheet: string; row: number; part?: string; product?: string }

/** Read one explicit identity from row; ambiguous, unresolved or unlocated values may never select a passport. */
function identity(row: ObservedRow, key: string) {
  const fields = row.fields.filter(f => f.field === key);
  if (!fields.length) return undefined;
  if (fields.some(f => f.status !== "candidate" || !f.literal?.trim() || !f.evidence.length)) return false;
  const values = [...new Set(fields.map(f => f.literal!.trim()))];
  return values.length === 1 ? values[0] : false;
}

/** Bind a published business row to its real workbook sheet and line, never to a URL-supplied product name. */
export function anchorFor(documentId: string, row: ObservedRow): PassportAnchor | undefined {
  const loc = row.locator;
  if (loc.kind !== "cells" || !loc.sheet || !loc.row || row.scopeKey && row.scopeKey !== loc.sheet) return;
  const part = identity(row, "partId"), product = identity(row, "productId");
  if (part === false || product === false || product && product !== loc.sheet) return;
  if (row.kind !== "material" && row.kind !== "document_context") return;
  if (row.kind === "material" ? !part : !product) return;
  return { documentId, row: loc.row, sheet: loc.sheet, part, product };
}

/** Select only the existing DPP engine's matching product and, for components, the cited physical BOM row. */
export function anchoredProduct(products: Product[], target: PassportAnchor) {
  return products.find(p => p.id === target.sheet && p.rows.some(r => r.source.documentId === target.documentId &&
    (!target.part || r.part === target.part && r.source.where === `${target.sheet} row ${target.row}`)));
}
