import type { Scanned } from "../intake/scanned";
import { sectionsIn } from "../intake/scanned";
import { rowsOf, type Row } from "../intake/tables";
import { escapeRegExp } from "../intake/text";
import type { Fact, Product } from "./model";

const COLUMNS = {
  part: /^(?:input p\/?n|part (?:no\.?|number|p\/n)|component)$/i,
  description: /^description$/i,
  quantity: /^(?:qty|quantity)$/i,
  unit: /^(?:uom|unit)$/i,
  supplier: /^(?:supplier|vendor|fournisseur)$/i,
  origin: /^(?:origin|country of origin|origine)$/i,
};
const PRODUCT_SHEET = /^[A-Z]{2,5}-\d{2,5}[A-Z]?$/;

type Columns = Record<keyof typeof COLUMNS, number>;

function columnsOf(row: Row): Columns | undefined {
  const at = Object.fromEntries(Object.entries(COLUMNS)
    .map(([key, pattern]) => [key, row.cells.findIndex((c) => pattern.test(c.trim()))])) as Columns;
  return Object.values(at).every((i) => i >= 0) ? at : undefined;
}

/** Products listed in a bill of materials workbook that gives each product its own sheet. */
export function productsIn(docs: Scanned[]): Product[] {
  const found = new Map<string, Product>();
  for (const { item, reading } of docs) {
    const open = new Map<string, Columns>();
    for (const row of rowsOf(reading)) {
      const columns = columnsOf(row);
      if (columns) {
        open.set(row.table, columns);
        continue;
      }
      const at = open.get(row.table);
      if (!at || !PRODUCT_SHEET.test(row.table)) continue;
      const cell = (i: number) => row.cells[i]?.trim() ?? "";
      if (!cell(at.part) || !cell(at.supplier)) continue;
      const product = found.get(row.table) ?? { id: row.table, rows: [] };
      if (!product.rows.some((r) => r.part === cell(at.part))) {
        product.rows.push({
          part: cell(at.part), description: cell(at.description), quantity: cell(at.quantity), unit: cell(at.unit),
          supplier: cell(at.supplier), origin: cell(at.origin),
          source: { file: item.file, where: row.where, documentId: item.documentId },
        });
      }
      found.set(row.table, product);
    }
  }
  return [...found.values()].sort((a, b) => a.id.localeCompare(b.id));
}

/** Columns of a requested-field table, when this row heads one. */
export function fieldColumns(row: Row) {
  const field = row.cells.findIndex((c) => /^(?:field|champ)\b/i.test(c.trim()));
  const value = row.cells.findIndex((c) => /^(?:value|valeur)$/i.test(c.trim()));
  return field >= 0 && value >= 0 ? { field, value } : undefined;
}

/** A working draft of a passport. It is something to check, never evidence for an answer. */
export function isDraft(doc: Scanned) {
  const rows = rowsOf(doc.reading);
  return rows.some(fieldColumns) && rows.some((r) => /passport|passeport|brouillon|\bdraft\b/i.test(r.cells.join(" ")));
}

/** Drawings, specification sheets and the product's own bill of materials sheet. */
export function engineeringDocs(docs: Scanned[], productId: string) {
  const id = new RegExp(`(?<![\\w])${escapeRegExp(productId)}(?!\\d)`, "i");
  return sectionsIn(docs.filter((d) => !isDraft(d))).filter(({ section }) => section.where.startsWith(`${productId}!`)
    || (id.test(section.flat) && /\bdwg no\b|product specification|engineering bom/i.test(section.flat)));
}

/** Every statement matching a pattern in the engineering documents; the first group is the value. */
export function statements(docs: Scanned[], productId: string, pattern: RegExp): Fact[] {
  return engineeringDocs(docs, productId).flatMap(({ item, section }) => {
    const value = section.flat.match(pattern)?.[1]?.trim();
    return value ? [{ value, source: { file: item.file, where: section.where, documentId: item.documentId } }] : [];
  });
}

export const MASS = /\bmass:? (\d+(?:[.,]\d+)? ?kg)\b/i;
export const CUSTOMER_PART = /customer p\/?n:? ([A-Z0-9]+(?:-[A-Z0-9]+)+)/i;
export const DRAWING = /\b(?:dwg no|drawing):? ([A-Z0-9]+(?:-[A-Z0-9]+)+(?: rev:? ?[A-Z0-9]\b)?)/i;
export const FASTENERS = /fasteners?: (.{4,90}?)(?= filler| finish| mass|$)/i;
export const ADDRESS = /(\d{1,5} [\p{Lu}][\p{L}' .]{2,40}(?:Road|Street|Drive|Avenue|Boulevard|Rd\.?|St\.),[^·|]{3,60}?[A-Z]\d[A-Z] ?\d[A-Z]\d(?:, Canada)?)/u;
