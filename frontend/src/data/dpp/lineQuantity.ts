import type { DirectoryEntry } from "../../api/evidenceDirectory";
import type { ObservedField, ObservedLocation } from "../../api/observations";
import type { PublishedReading } from "../../api/client";

export type PassportField = ObservedField & { reconciledQuantity?: string; correctedFrom?: string; decisionVersion?: number };
/** Show a unit only when it belongs to this published field and is not already present in its printed value. */
export function passportFieldValue(field: PassportField) {
  if (field.reconciledQuantity) return field.reconciledQuantity;
  const value = field.literal?.trim() ?? "";
  if (field.field === "quantity" && field.unit && /^\d+(?:[.,]\d+)?$/.test(value)) return value + " " + field.unit;
  if ((field.field === "unitCost" || field.field === "extendedCost") && field.unit && /^[A-Z]{3}$/.test(field.unit) &&
      !value.split(/\s+/).includes(field.unit)) return value + " " + field.unit;
  return value;
}
const GROUPED = /^[1-9]\d{0,2}(?:,\d{3}){1,3}$/;
const MONEY = /^(?:0|[1-9]\d{0,9}|[1-9]\d{0,2}(?:,\d{3}){1,3})\.\d{2}$/;

/** Return a single field of the requested kind, never choose between conflicting columns. */
function only(entry: DirectoryEntry, name: string) {
  const matches = entry.fields.filter(f => f.field === name);
  return matches.length === 1 ? matches[0] : undefined;
}

/** Limit additional private reads to cited, unresolved comma-grouped quantities and explicit same-row prices. */
export function pendingLineQuantity(entry: DirectoryEntry) {
  const q = only(entry, "quantity"), price = only(entry, "unitCost");
  return entry.kind === "material" && entry.locator?.kind === "page" && q?.status === "unresolved" &&
    q.unit === null && q.normalized === null && GROUPED.test(q.literal ?? "") && price?.status === "candidate" &&
    !!price.unit && /^[A-Z]{3}$/.test(price.unit) && !entry.fields.some(f => f.field === "quantityUnit");
}

/** Compare only positive transcript coordinates on a single printed page and fragment. */
function at(a: ObservedLocation, b: ObservedLocation) {
  return a.kind === "page" && b.kind === "page" && a.page === b.page && a.fragment === b.fragment && a.line === b.line &&
    !!a.page && !!a.fragment && !!a.line && !a.row && !b.row;
}

/** Split only a fully delimited OCR table row, without guessing positions from whitespace. */
function cells(line: string | undefined) {
  const s = line?.trim();
  return s?.startsWith("|") && s.endsWith("|") ? s.slice(1, -1).split("|").map(value => value.trim()) : [];
}

/** Verify the saved reading, cited quantity and exact same-line money in cents; never supply a unit. */
export async function reconcileLineQuantity(entry: DirectoryEntry, fingerprint: string, published: PublishedReading): Promise<PassportField | undefined> {
  const { reading, sourceJson } = published;
  if (!pendingLineQuantity(entry) || reading.documentId !== entry.documentId || !sourceJson || !crypto.subtle) return;
  const hash = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(sourceJson));
  if (Array.from(new Uint8Array(hash), b => b.toString(16).padStart(2, "0")).join("") !== fingerprint) return;
  const q = only(entry, "quantity")!, price = only(entry, "unitCost")!, part = only(entry, "partId");
  if (!part || part.status !== "candidate" || !part.literal || q.evidence.length !== 2) return;
  const loc = entry.locator!, head = q.evidence[1].locator;
  const fragment = reading.fragments[(loc.fragment ?? 0) - 1];
  if (fragment?.locator.kind !== "page" || fragment.locator.page !== loc.page || fragment.method !== "ocr" ||
      !at(q.evidence[0].locator, loc) || !at(head, { ...loc, line: loc.line! - 2 })) return;
  const lines = fragment.text.split(/\r\n|[\n\r]/);
  const labels = cells(lines[head.line! - 1]), values = cells(lines[loc.line! - 1]), rule = cells(lines[head.line!]);
  if (labels.length !== 5 || values.length !== 5 || rule.length !== 5 || !rule.every(s => /^:?-{3,}:?$/.test(s))) return;
  const qty = labels.findIndex(s => /^(?:qty\.?|quantity|cantidad|cant\.?|qté\.?|quantité)$/i.test(s));
  const code = labels.findIndex(s => /^(?:item|part(?: number)?|código de pieza)$/i.test(s));
  const desc = labels.findIndex(s => /^(?:description|descripción)$/i.test(s));
  const unit = labels.findIndex(s => s.toLowerCase() === `unit price (${price.unit})`.toLowerCase());
  const total = labels.findIndex(s => s.toLowerCase() === `total (${price.unit})`.toLowerCase());
  if ([qty, code, desc, unit, total].includes(-1)) return;
  for (const [field, index] of [[q, qty], [price, unit], [part, code]] as const) {
    const [value, header] = field.evidence;
    if (field.evidence.length !== 2 || !at(value.locator, loc) || !at(header.locator, head) ||
        value.excerpt !== values[index] || header.excerpt !== labels[index] || field.literal !== values[index]) return;
  }
  if (!MONEY.test(values[unit]) || !MONEY.test(values[total])) return;
  const quantity = q.literal!.replace(/,/g, ""), cents = BigInt(values[unit].replace(/[,.]/g, ""));
  if (cents <= 0n || BigInt(quantity) * cents !== BigInt(values[total].replace(/[,.]/g, ""))) return;
  return { ...q, reconciledQuantity: quantity };
}
