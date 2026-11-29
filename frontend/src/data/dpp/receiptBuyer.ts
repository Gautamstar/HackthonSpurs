import type { DirectoryEntry } from "../../api/evidenceDirectory";
import type { ObservedField } from "../../api/observations";
import { receiptLocation } from "../ficheSource";
import { draftDigest } from "./draftLink";

export interface ReceiptBuyerSelection {
  entry: string;
  version: number;
  mask: string;
  digest: string;
  cursor?: string;
}

const HEX = /^[a-f0-9]{64}$/;
const CURSOR = /^[A-Za-z0-9_-]{87}$/;
const MASK = /^[a-f0-9]{1,64}$/;

/** Read the first literal shown for the requested field names; no identity is inferred from another row. */
export function passportValue(fields: ObservedField[], names: string[]) {
  return fields.find(field => names.includes(field.field))?.literal || undefined;
}

/** Keep only literal candidate fields with supported source coordinates; preserve repeated fields and evidence order. */
export function passportFields(entry: DirectoryEntry): ObservedField[] {
  const classified = entry.fields.filter(f => f.field === "documentConfirmedHs");
  return entry.fields.filter(f => (f.field !== "documentConfirmedHs" || classified.length === 1 &&
    !!f.normalized && /^[0-9]{4}(?:[. ]?[0-9]{2}){1,3}$/.test(f.literal?.trim() ?? "") &&
    f.evidence.length >= 2 && f.evidence.every(e => receiptLocation(e.locator) && (!e.cellSource || e.cellSource === "literal"))) &&
    f.field !== "sourceText" && f.status === "candidate" && f.literal?.trim() &&
    f.evidence.some(e => receiptLocation(e.locator)));
}

/** Encode selected field positions without placing document text or a raw row key in the link. */
export function receiptFieldMask(count: number, selected: ReadonlySet<number>) {
  if (!count || count > 256) return "";
  const nibbles = Array<number>(Math.ceil(count / 4)).fill(0);
  selected.forEach(i => { if (i >= 0 && i < count) nibbles[i >> 2] |= 1 << (i % 4); });
  return nibbles.map(n => n.toString(16)).join("");
}

/** Decode the field mask only when its size and all bit positions fit the current material. */
export function receiptMaskIndices(mask: string, count: number) {
  if (!MASK.test(mask) || mask.length !== Math.ceil(count / 4)) return;
  const selected = new Set<number>();
  for (let i = 0; i < mask.length * 4; i++) {
    if (!(parseInt(mask[i >> 2], 16) & 1 << (i % 4))) continue;
    if (i >= count) return;
    selected.add(i);
  }
  return selected.size ? selected : undefined;
}

/** Scope a buyer link to exactly one upload, published row, ordered field set and preview selection. */
export function receiptBuyerDigest(entry: DirectoryEntry, fields: ObservedField[], fingerprint: string, mask: string) {
  return draftDigest(entry.documentId, entry.projectionVersion!, fingerprint,
    JSON.stringify([entry.id, entry.rowKey, fields, mask]));
}

/** Parse all and only the fixed buyer-view parameters; the selector is not an access credential. */
export function parseReceiptBuyer(query: URLSearchParams): ReceiptBuyerSelection | undefined {
  const entry = query.get("entry"), digest = query.get("digest"), mask = query.get("fields");
  const version = query.get("projectionVersion"), cursor = query.get("cursor") ?? undefined;
  if (query.size !== (cursor ? 6 : 5) || query.get("view") !== "buyer" ||
    !entry || !HEX.test(entry) || !digest || !HEX.test(digest) || !mask || !MASK.test(mask) ||
    !version || !/^[1-9][0-9]{0,8}$/.test(version) || cursor !== undefined && !CURSOR.test(cursor)) return;
  return { entry, version: Number(version), digest, mask, cursor };
}

/** Write the authenticated relative passport URL; selectors contain only bounded, opaque identifiers. */
export function receiptBuyerHref(id: string, pin: ReceiptBuyerSelection) {
  const q = new URLSearchParams({ view: "buyer", entry: pin.entry, projectionVersion: String(pin.version),
    fields: pin.mask, digest: pin.digest });
  if (pin.cursor) q.set("cursor", pin.cursor);
  return "#/passports/" + encodeURIComponent(id) + "?" + q;
}
